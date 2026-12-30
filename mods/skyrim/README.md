# SkyRun: Skyrim Special Edition

Walk or run on a treadmill to move your character in **Skyrim Special Edition** (also called Anniversary Edition).

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course, your map
marker or the road. Sessions are saved as FIT and TCX files. It is the Skyrim version of [GTRunV](../gta5/README.md) and
[GTRunIV](../gta4/README.md).

> **Not tried in the game yet.** It builds, and the parts that do not need the game are tested, including finding the way
> over the game's own map. Movement, the camera, the keys, the menu and the drawing have not been run. **Save your game
> first**, and see [To check in the game](#to-check-in-the-game).

## Setup

Set up the [bridge](../../bridge/README.md) first. You also need:

1. [SKSE](https://skse.silverlock.org/), the version for your Skyrim. Start the game with `skse64_loader.exe`.
2. [Address Library for SKSE Plugins](https://www.nexusmods.com/skyrimspecialedition/mods/32444), the file for your version.
   Without it the game stops with an error when it starts.
3. To build the mod: Visual Studio with "Desktop development with C++", which has everything else.

Made for Skyrim 1.7.104 with SKSE 2.3. Not for Skyrim VR, nor the 2011 edition.

```powershell
.\deploy.ps1       # builds the bridge and the mod, and installs the mod; close Skyrim first. Game elsewhere? Add -SkyrimDir
```

The first build downloads and compiles libraries, which takes several minutes.

Not compatible with True Directional Movement, which also takes over the camera. Mods that change how fast you walk or
run are fine: measure the speeds again.

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand on level, open ground, put your weapon away, and choose Options, "Measure the speeds" in the
   menu (F7). Your character walks and runs for half a minute.
4. Stand somewhere open and press **Home**. Wait until the screen no longer says it is connecting.
5. Start the belt from the treadmill console at a slow walk.

To try it without the treadmill, turn on "Simulated treadmill" under Bridge in the menu. It speeds up to 9 mph over 30 seconds, slows down, pauses, walks,
loses its signal, and repeats.

| Key | What it does |
|---|---|
| Home | Follow the treadmill, or stop following |
| Delete | Autopilot on or off |
| F7 | Menu. Not F9 as in the GTA mods, because that loads your last quicksave |
| End | Stop following, and quit the bridge. Home starts it again |

In the menu, use the number pad: 8 and 2 move, 4 and 6 change a value, 5 chooses and 0 goes back. The arrow keys, Enter and
Backspace work too. The game does not notice the keys that the menu uses.

While the belt is stopped you have your normal controls back. While it is moving you, your stamina stays full.
**Opening the game's own menus pauses the character, not the belt.**

**Enemies and animals ignore you** from when you press Home until you stop following, also while the belt is stopped, and
fights that have begun end. To fight on your walk, turn that off under Options. It does not remove a bounty, and traps, falls and
fights that a quest starts can still hurt you.

**Can't be hurt**, under Options, stops that too. It is off until you turn it on, and then works for as long as you follow the
treadmill. It is the game's own god mode (`tgm` in the console), so magicka, stamina and what you can carry are unlimited too.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, as in the GTA mods.
The speed, pace and distance on screen are always the treadmill's. You cannot run while you carry too much, and a drawn
weapon or sneaking slows you down.

## The bridge

The mod starts the bridge with the game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `bridge\config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and use `bridge\start.ps1`. If you move this folder, run
`deploy.ps1` again.

## Courses and autopilot

- **Courses** in the menu takes you to the start and follows its waypoints. There are 13, from 0.5 to 5.7 miles, nearly all
  on roads, such as Riverwood to Whiterun and the Seven Thousand Steps. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next waypoint, or to the marker you set on the map. With neither, it follows the road
  you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to roads and paths even if that is longer, and *Direct* goes the shortest
  way that can be walked. It never jumps down from a ledge.
- **Show the path:** dots on the ground show where the autopilot is going, and a gold diamond marks the next waypoint.
- **Places** in the menu takes you to a town, a city or a landmark. Its cell loads as after fast travel.
- **Camera** in the menu: look around on autopilot, in third person. Every so often the camera glances to a side or up, for a few
  seconds; all of that can be changed. Move the camera yourself to take over. With "Look at sights" on, it often picks one of
  37 landmarks nearby, such as Dragonsreach, instead.
- **Wander** sends the autopilot to one random place after another.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".
Changing the time can upset quests that wait for a certain hour.

The autopilot works outdoors only. The five walled cities are worlds of their own, so walk through the gate yourself. It does
not watch for wolves. To add courses, put the files in `Documents\My Games\Skyrim Special Edition\SkyRun\Courses`. They
are in [GTBikeV](https://github.com/gtbikev/courses)'s format, with positions as the console's `getpos` shows them.

## Activities

Each session with a minute or more of movement is saved to
`Documents\My Games\Skyrim Special Edition\SkyRun\Activities` when you stop following, and once a minute until then.
Distance and speed are the treadmill's. The route is the one you took in the game, placed on the Pacific Ocean.

Each session is saved as both FIT and TCX. Import only one of the two, or the app may count the session twice.
Calories are the treadmill's own estimate; if it reports none, they are 0 in the TCX file, which requires them.
The FIT file also has the total ascent at the treadmill's incline, if it reports that. The altitude is the game's.

The bridge does the recording, so a walk is also saved if the game crashes. If you restart the bridge during a walk, the
rest becomes a second activity, and the distance on screen starts again from 0. Loading a saved game ends the session.

**Files older than 30 days are deleted for good** when the bridge starts. To keep one, rename it or move it elsewhere.

## Incline control

**This moves the treadmill.** It is off until you turn it on in two places:

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes,
   which can take a few minutes, saves the one that works and turns on "Allow incline control". Or enter the code yourself.
   Start with a low "never above". Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Skyrim is much steeper than Los Santos, so the treadmill is often at your limit. Lower "Hill strength" if that is too much.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in
  `Documents\My Games\Skyrim Special Edition\SkyRun\SkyRunConfig.ini`. Close the game before editing it.
- The bridge's own settings are in `bridge\config.local.toml`, which the Bridge menu changes.
- The mod stores nothing in your saved games. A weather you have forced is the exception: give it back before you save.

## Troubleshooting

All logs are in `Documents\My Games\Skyrim Special Edition\SkyRun`, except SKSE's own.

- **The game stops at the start with an error about an address library:** install the file for exactly your version of Skyrim.
- **No message at the main menu:** start the game with `skse64_loader.exe`. Then look in `skse64.log` and `SkyRun.log` in
  `Documents\My Games\Skyrim Special Edition\SKSE`.
- **After a game update:** SKSE and Address Library need new versions. The mod itself may not.
- **The mod says that it has stopped:** the reason is in `errors.log`. Restart the game.
- **The character is faster or slower than it should be:** measure the speeds again. `speeds.csv` has the results.
- **The autopilot gets stuck or goes round in circles:** `autopilot.log` records where it was going, every second. The
  previous session's is `autopilot.old.log`.
- **The camera misbehaves on autopilot:** `camera.log` shows who had it, and when.
- **The bridge does not start or stops:** the reason is on the screen and in `bridge.log`. If you started it yourself, check
  that `port` in its config matches the one in the Bridge menu.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).

## To check in the game

With "Simulated treadmill" on, and the real belt off, in a saved game you can lose:

1. The welcome message shows at the main menu, and in the game the menu opens and works with the number pad.
2. "Measure the speeds" gives sensible speeds, and does not say that the character fails to slow down.
3. The character walks, jogs and sprints smoothly, and stops when the signal is lost.
4. Your normal controls work as before once you stop following: walking speed, running and sprinting.
5. The autopilot gets through a whole course, on the road, and the dots lie on the ground.
6. The camera stays behind the character on autopilot, looks around without jerks, and gives control back.
7. Jumping to a place and starting a course do not drop the character through the ground.
8. Typing the treadmill's address does nothing in the game.
9. Loading another saved game while walking stops the walk, and nothing of the mod stays behind.
10. Wolves and bandits ignore you while following, also in the middle of a fight, and notice you again afterwards.
11. With "Can't be hurt" on, a fall does no harm while following, and does again afterwards.
12. The slope on screen makes sense on a hill, and is about 0 on a bridge.

## How it knows the roads

The mod reads the navigation meshes that Skyrim's own people walk on from the game's plugin files, without changing them:
`Skyrim.esm`, and then every other active plugin in load order, so roads changed by a mod count too. Outdoors that is over
2 million triangles, of which 52,000 are marked as road. Reading them takes about a second, on another thread, the first time you
use the autopilot in a world, and takes some memory. `Core/NavMap.cpp` has the format, and the tests walk every course
on the installed game's map.

## Tests

```powershell
.\build.ps1 -Test
```

The tests of the real map need the game; set `SKYRIM_DIR` if it is not in Steam's usual folder. To include the test that starts
and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`.

## Libraries

[CommonLibSSE-NG](https://github.com/alandtse/CommonLibSSE-NG), which finds the way into the game, is under the GPL 3 or later,
with exceptions for modding. If you give `SkyRun.dll` to others, the GPL applies to it: offer them the source too. Building it for
yourself asks nothing of you. The others are Dear ImGui, nlohmann/json, zlib, spdlog, rapidcsv, Xbyak and DirectXTK.
