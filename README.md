# Smart RWR

A BepInEx mod for Nuclear Option (0.35). The missile alarm tone tells you how close the missile is.

When a missile is fired at you, the mod calculates the time the missile needs to reach your aircraft
(range / closing speed). While the missile is far, the alarm plays slow and low. When the ETA goes down,
the tone gets faster and higher. When the ETA goes up again (you turn away, the missile loses energy),
the tone slows down and goes flat.

## Credits

Based on **Smart RWR** by **JUSTJ7780**. The original mod is no longer maintained; this is a rewrite for
Nuclear Option 0.35 with the same idea and the same pitch curve.

Changes from the original:

- Works with the 0.35 missile alarm (one alarm per seeker type). Each alarm uses the ETA of its own missiles.
- No dependency on NO UI Framework. Settings are plain BepInEx config keys
  (shown in-game by BepInEx ConfigurationManager if you have it installed).
- Uses the missiles the game warns you of, not the true target of every missile.
- Compatible with CNO-EVIL: it keeps the CNO-EVIL datalink alarm pitch, and missiles that you know of only
  through the datalink do not change the tone.

## Install

1. Install BepInEx 5 for Nuclear Option.
2. Put `SmartRWR.dll` in `BepInEx/plugins/SmartRWR/`.
3. If you had the old mod: delete `Smart.RWR.updated.dll` (and `NO.UI.Framework.dll` if no other mod uses it).

## Configuration

File: `BepInEx/config/com.smartrwr.nuclearoption.cfg`

| Section | Key | Default | Effect |
|---|---|---|---|
| General | Enabled | true | False: the game pitch. |
| General | Max Missile Distance | 40000 | Missiles farther than this (m) do not change the pitch. |
| ARH, SARH, ARAD, IR, Optical, Laser, INS | Start Pitch | 0.5 | Pitch while the ETA is more than ETA Warning. |
| same | Impact Pitch | 4.5 | Pitch at impact. |
| same | ETA Warning (sec) | 12 | ETA at which the pitch starts to rise. |

Pitch = Lerp(Start Pitch, Impact Pitch, t^2), t = 1 - ETA / ETA Warning.

## License

MIT, see [LICENSE](LICENSE). The idea and the pitch curve come from the original Smart RWR by JUSTJ7780;
the code in this repository is a new implementation.

## Build

```
dotnet build SmartRwr.csproj -c Release -p:GameDir="<path to Nuclear Option>"
```

The build copies the DLL into `BepInEx/plugins/SmartRWR`. Add `-p:CopyToGame=false` to build only.
