# GTRunV: Grand Theft Auto V

Walk or run on a treadmill to move your character in **GTA V Enhanced, Story Mode**.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course or your
map waypoint. Sessions are saved as FIT and TCX files.

> **Never use this in GTA Online.** It needs BattlEye off, and mods can get you banned.

## Setup

Set up the [bridge](../../bridge/README.md) first. You also need these in the game folder:

- [ScriptHookV](https://www.dev-c.com/gtav/scripthookv/)
- [ScriptHookVDotNet Enhanced](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/releases)

Tested together: GTA V Enhanced 1.0.1158.16, ScriptHookV 3889.0/1158.13, SHVDN Enhanced 1.1.0.6. A game update
can break them, so hold back updates.

```powershell
.\deploy.ps1       # builds the mod and installs it; close GTA first. Game elsewhere? Add -GtaDir
```

## Play

1. Turn BattlEye off: in the Rockstar launcher's settings, or with the Steam launch option `-nobattleye`.
2. Close the iFit app, which can hold the treadmill's Bluetooth connection.
3. Start the [bridge](../../bridge/README.md) with `bridge\start.ps1` and wait for `[connected]`.
4. Start Story Mode, stand somewhere open, and press **Home**.
5. Start the belt from the treadmill console at a slow walk.

To try it without the treadmill, add `--sim`. It speeds up to 9 mph over 30 seconds, slows down, pauses, walks,
loses its signal, and repeats.

| Key | What it does |
|---|---|
| Home | Follow the treadmill, or stop following |
| Delete | Autopilot on or off |
| F9 | Menu |
| End | Stop following, and quit the bridge |

While the belt is stopped you have your normal controls back. While it is moving you, people ignore you and you
cannot get a wanted level; both can be turned off in the menu.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, because GTA's
animations look slow at true speed. The speed, pace and distance on screen are always the treadmill's.

## Courses and autopilot

- **Courses** in the menu takes you to the start and follows its checkpoints. It lists the 14 marked for running;
  "Show all courses" adds the other 26. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next checkpoint, or to the waypoint you set on the map. With neither, it just
  follows the road you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to the road's edge, *Sidewalks* uses them where there are any and the
  road's edge elsewhere, and *Direct* goes the shortest way over any ground. Off-road checkpoints are always direct.
- **Use crosswalks:** on sidewalks, it crosses streets at a crosswalk if there is one within a short detour. It does not
  wait for the lights.
- **Path on the minimap:** a blue line shows where the autopilot is going. Turn it off in the menu.
- **Places** in the menu takes you to one of 43 named spots around the map.
- **Camera** in the menu: look around on autopilot. Every 20 seconds the camera glances 45 degrees to a side or 20 up, for
  5 seconds; all of that can be changed. Move the camera yourself to take over.
  With "Look at sights" on, it often picks one of 41 landmarks that is in view, such as the Vinewood Sign, instead.
  If it does not look around, `Documents\Rockstar Games\GTAV Enhanced\GTRunV\camera.log` shows why.
- **Wander** sends the autopilot to one random place after another.

**World** in the menu sets the weather and the time of day. Both then run on as usual.

The autopilot does not watch for traffic. The courses come from [GTBikeV](https://github.com/gtbikev/courses).
To add more, put the files in `Documents\Rockstar Games\GTAV Enhanced\ModSettings\GTRunV\Courses`.

## Activities

Each session with a minute or more of movement is saved to
`Documents\Rockstar Games\GTAV Enhanced\GTRunV\Activities` when you stop following, and once a minute until then.
Distance and speed are the treadmill's. The route is the one you took in the game, placed on the Pacific Ocean.

Each session is saved as both FIT and TCX. Import only one of the two, or the app may count the session twice. TCX
requires calories, which are not measured, so they are 0.

**Files older than 30 days are deleted for good** when the mod starts. To keep one, rename it or move it elsewhere.

## Incline control

**This moves the treadmill.** It is off until you turn it on in two places:

1. In `bridge\config.local.toml`, under `[incline]`: `enabled = true` and your `activation_code`, which
   `ifit activate` finds (see the [bridge](../../bridge/README.md)). Start with a low `max_pct`. Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\Rockstar Games\GTAV Enhanced\ModSettings\GTRunVConfig.ini`. Press Insert
  in the game to reload after editing it, before using the menu, which saves over the file.
- `bridge\config.local.toml` for the treadmill address and speed smoothing.

## Troubleshooting

- **A screensaver starts while you walk:** if it is Steam Big Picture's, turn off "Show screensavers when playing a
  game" in Steam's settings, under Customization.
- **The autopilot gets stuck or goes round in circles:** `Documents\Rockstar Games\GTAV Enhanced\GTRunV\autopilot.log`
  records where it was going, every second. The previous session's is `autopilot.old.log`.
- **`Bridge not running` in the game:** start the bridge, and check that `port` in its config matches
  `BridgePort` in the mod's.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).
- **The mod stops or its menu closes by itself:** look in `Documents\Rockstar Games\GTAV Enhanced\GTRunV\errors.log`.
- **No message when the game loads:** look in `ScriptHookV.log` and `ScriptHookVDotNet.log` in the game folder.

## Tests

```powershell
dotnet test tests\GTRunV.Core.Tests
```
