using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace SmartRwr
{
    /// <summary>
    /// Postfix on the private ThreatList.MissileAlarm.ManageAlarmSound (one alarm per seeker type, called each
    /// frame by ThreatList.Update while a missile warning is shown). It sets the pitch of the alarm source from
    /// the ETA of the nearest missile that this alarm warns of.
    ///
    /// CNO-EVIL (optional): its own postfix sets the alarm pitch to its datalink pitch or to 1 first; this patch
    /// runs after it and multiplies that pitch. Missiles that CNO-EVIL warns only through the datalink (no own
    /// sensor contact) do not give an ETA.
    /// </summary>
    [HarmonyPatch]
    [HarmonyAfter(CnoEvilGuid)]
    internal static class AlarmPitchPatch
    {
        private const string CnoEvilGuid = "com.cnoevil.nuclearoption.overhaul";
        private const float NoThreatEta = float.MaxValue;
        private const float MinClosingSpeed = 10f;

        private static readonly Type s_alarmType = AccessTools.Inner(typeof(ThreatList), "MissileAlarm");
        private static readonly Func<object, AudioSource> f_alarmSource = FieldGetter<AudioSource>("alarmSource");
        private static readonly Func<object, List<Missile>> f_missiles = FieldGetter<List<Missile>>("missiles");
        private static readonly Func<object, string> f_seekerType = FieldGetter<string>("seekerType");

        private static bool s_linkResolved;
        private static bool s_cnoEvilPatched;
        private static Func<bool> s_cnoEvilActive;
        private static Func<Aircraft, Missile, bool> s_cnoEvilDatalinkOnly;

        private static bool s_errorLogged;

        [HarmonyPrepare]
        public static bool Prepare()
        {
            bool ok = s_alarmType != null && f_alarmSource != null && f_missiles != null && f_seekerType != null;
            if (!ok && SmartRwrPlugin.Log != null)
            {
                SmartRwrPlugin.Log.LogError("ThreatList.MissileAlarm not found or changed: the alarm keeps the game pitch.");
            }
            return ok;
        }

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod()
        {
            return AccessTools.Method(s_alarmType, "ManageAlarmSound");
        }

        [HarmonyPostfix]
        public static void Postfix(object __instance)
        {
            try
            {
                AudioSource source = f_alarmSource(__instance);
                if (source == null) return;
                if (!s_linkResolved) ResolveCnoEvilLink();

                // CNO-EVIL writes the pitch before this postfix on each call. Without it the game never changes
                // the pitch after Setup, so the base is 1.
                float basePitch = s_cnoEvilPatched ? source.pitch : 1f;
                float pitch = basePitch;

                if (SmartRwrPlugin.Enabled.Value)
                {
                    float eta = GetNearestEta(f_missiles(__instance));
                    if (eta < NoThreatEta)
                    {
                        SmartRwrPlugin.AlarmSettings settings = SmartRwrPlugin.GetSettings(f_seekerType(__instance));
                        float start = settings.StartPitch.Value;
                        float impact = settings.ImpactPitch.Value;
                        float warning = settings.EtaWarning.Value;
                        float factor = start;
                        if (warning > 0f && eta <= warning)
                        {
                            float t = Mathf.Clamp01(1f - eta / warning);
                            factor = Mathf.Lerp(start, impact, t * t);
                        }
                        pitch = basePitch * factor;
                    }
                }

                if (source.pitch != pitch) source.pitch = pitch;
            }
            catch (Exception ex)
            {
                if (!s_errorLogged)
                {
                    s_errorLogged = true;
                    SmartRwrPlugin.Log.LogError("AlarmPitchPatch: " + ex);
                }
            }
        }

        /// <summary>
        /// Time (s) until the nearest closing missile of the list reaches the local aircraft, or NoThreatEta.
        /// ETA = range / closing speed (same as the original mod).
        /// </summary>
        private static float GetNearestEta(List<Missile> missiles)
        {
            if (missiles == null || missiles.Count == 0) return NoThreatEta;
            Aircraft own;
            if (!GameManager.GetLocalAircraft(out own) || own == null || own.disabled) return NoThreatEta;
            Rigidbody ownRb = own.rb;
            if (ownRb == null) return NoThreatEta;

            bool cnoEvilActive = s_cnoEvilActive != null && s_cnoEvilActive();
            Vector3 ownPos = own.transform.position;
            Vector3 ownVel = ownRb.linearVelocity;
            float maxDist = SmartRwrPlugin.MaxMissileDistance.Value;
            float maxSqr = maxDist * maxDist;
            float best = NoThreatEta;

            for (int i = 0; i < missiles.Count; i++)
            {
                Missile missile = missiles[i];
                if (missile == null || missile.disabled) continue;
                if (cnoEvilActive && s_cnoEvilDatalinkOnly != null && s_cnoEvilDatalinkOnly(own, missile)) continue;
                Rigidbody rb = missile.rb;
                if (rb == null) continue;

                Vector3 toOwn = ownPos - missile.transform.position;
                float sqr = toOwn.sqrMagnitude;
                if (sqr <= 0.0001f || sqr > maxSqr) continue;
                float range = Mathf.Sqrt(sqr);
                float closing = Vector3.Dot(rb.linearVelocity - ownVel, toOwn / range);
                if (closing <= MinClosingSpeed) continue;
                float eta = range / closing;
                if (eta < best) best = eta;
            }
            return best;
        }

        /// <summary>Soft link to CNO-EVIL by reflection: no compile or load dependency.</summary>
        private static void ResolveCnoEvilLink()
        {
            s_linkResolved = true;
            try
            {
                BepInEx.PluginInfo info;
                if (!Chainloader.PluginInfos.TryGetValue(CnoEvilGuid, out info) || info.Instance == null) return;
                Assembly asm = info.Instance.GetType().Assembly;

                Patches patches = Harmony.GetPatchInfo(TargetMethod());
                if (patches != null)
                {
                    foreach (Patch p in patches.Postfixes)
                    {
                        if (p.owner == CnoEvilGuid) { s_cnoEvilPatched = true; break; }
                    }
                }

                Type config = asm.GetType("CnoEvil.Config.CnoEvilConfig");
                PropertyInfo active = config != null ? config.GetProperty("IsModActive", BindingFlags.Public | BindingFlags.Static) : null;
                MethodInfo activeGetter = active != null ? active.GetGetMethod() : null;
                if (activeGetter != null) s_cnoEvilActive = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), activeGetter);

                Type model = asm.GetType("CnoEvil.Core.MissileWarningModel");
                MethodInfo datalinkOnly = model != null
                    ? model.GetMethod("IsDatalinkOnly", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Aircraft), typeof(Missile) }, null)
                    : null;
                if (datalinkOnly != null && datalinkOnly.ReturnType == typeof(bool))
                {
                    s_cnoEvilDatalinkOnly = (Func<Aircraft, Missile, bool>)Delegate.CreateDelegate(typeof(Func<Aircraft, Missile, bool>), datalinkOnly);
                }

                SmartRwrPlugin.Log.LogInfo("CNO-EVIL found: alarm patch " + (s_cnoEvilPatched ? "chained" : "not found")
                    + ", datalink filter " + (s_cnoEvilDatalinkOnly != null && s_cnoEvilActive != null ? "on" : "off") + ".");
            }
            catch (Exception ex)
            {
                s_cnoEvilPatched = false;
                s_cnoEvilActive = null;
                s_cnoEvilDatalinkOnly = null;
                SmartRwrPlugin.Log.LogWarning("CNO-EVIL link failed, running standalone: " + ex.Message);
            }
        }

        private static Func<object, T> FieldGetter<T>(string name)
        {
            if (s_alarmType == null) return null;
            FieldInfo field = AccessTools.Field(s_alarmType, name);
            if (field == null || !typeof(T).IsAssignableFrom(field.FieldType)) return null;
            ParameterExpression obj = Expression.Parameter(typeof(object), "obj");
            Expression body = Expression.Field(Expression.Convert(obj, s_alarmType), field);
            if (field.FieldType != typeof(T)) body = Expression.Convert(body, typeof(T));
            return Expression.Lambda<Func<object, T>>(body, obj).Compile();
        }
    }
}
