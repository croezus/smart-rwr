using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace SmartRwr
{
    /// <summary>
    /// The looping missile alarm changes its pitch with the ETA of the nearest missile it warns of:
    /// low while the missile is far, rising to impact.
    /// Based on Smart RWR by JUSTJ7780 (no longer maintained), rewritten for Nuclear Option 0.35.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class SmartRwrPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.smartrwr.nuclearoption";
        public const string Name = "Smart RWR";
        public const string Version = "6.0.0";

        internal sealed class AlarmSettings
        {
            public ConfigEntry<float> StartPitch;
            public ConfigEntry<float> ImpactPitch;
            public ConfigEntry<float> EtaWarning;
        }

        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<float> MaxMissileDistance;

        private static readonly Dictionary<string, AlarmSettings> s_settings =
            new Dictionary<string, AlarmSettings>(StringComparer.OrdinalIgnoreCase);
        private static AlarmSettings s_fallback;

        private static readonly string[] SeekerTypes = { "ARH", "SARH", "ARAD", "IR", "Optical", "Laser", "INS" };

        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Enabled = Config.Bind("General", "Enabled", true,
                "Change the pitch of the missile alarm with the missile ETA. False: the game pitch.");
            MaxMissileDistance = Config.Bind("General", "Max Missile Distance", 40000f,
                "Missiles farther than this distance (m) do not change the pitch.");

            for (int i = 0; i < SeekerTypes.Length; i++)
            {
                s_settings[SeekerTypes[i]] = BindAlarm(SeekerTypes[i]);
            }
            s_fallback = s_settings["IR"];

            _harmony = new Harmony(Guid);
            try
            {
                _harmony.PatchAll(typeof(SmartRwrPlugin).Assembly);
                Logger.LogInfo(Name + " " + Version + " loaded (based on Smart RWR by JUSTJ7780).");
            }
            catch (Exception ex)
            {
                Logger.LogError("Harmony patch failed, the alarm keeps the game pitch: " + ex);
            }
        }

        private AlarmSettings BindAlarm(string section)
        {
            return new AlarmSettings
            {
                StartPitch = Config.Bind(section, "Start Pitch", 0.5f,
                    "Alarm pitch while the missile ETA is more than ETA Warning (1 = game pitch)."),
                ImpactPitch = Config.Bind(section, "Impact Pitch", 4.5f,
                    "Alarm pitch at impact (ETA 0)."),
                EtaWarning = Config.Bind(section, "ETA Warning (sec)", 12f,
                    "ETA (s) at which the pitch starts to rise from Start Pitch to Impact Pitch."),
            };
        }

        internal static AlarmSettings GetSettings(string seekerType)
        {
            AlarmSettings settings;
            if (seekerType != null && s_settings.TryGetValue(seekerType, out settings)) return settings;
            return s_fallback;
        }

        private void OnDestroy()
        {
            if (_harmony != null) _harmony.UnpatchSelf();
        }
    }
}
