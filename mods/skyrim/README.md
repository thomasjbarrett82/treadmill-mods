# SkyRun: Skyrim Special Edition

Walk or run on a treadmill to move your character in **Skyrim Special Edition** (also called Anniversary Edition).

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course, your map
marker or the road. Sessions are saved as FIT and TCX files. It is the Skyrim version of [GTRunV](../gta5/README.md) and
[GTRunIV](../gta4/README.md).

> **Tested in the game** on 2026-12-30. After a change or a game update, see [To check in the game](#to-check-in-the-game), and **save your
> game first**. Looking around on autopilot works only in third person.

**Step by step:** [Setup](#setup) · [Play](#play) · [Walk a course](#walk-a-course) · [Make your own courses](#make-your-own-courses)

## Setup

1. Install [SKSE](https://skse.silverlock.org/), the version for your Skyrim. From now on, start the game with `skse64_loader.exe`.
2. Install [Address Library for SKSE Plugins](https://www.nexusmods.com/skyrimspecialedition/mods/32444), the file for your version. Without
   it the game stops with an error when it starts.
3. Install [Microsoft's Visual C++ runtime](https://aka.ms/vc14/vc_redist.x64.exe), if you do not have it. The installer checks.
4. Download `SkyRun-<version>.zip` from the [releases](https://github.com/thomasjbarrett82/treadmill-mods/releases?q=skyrim) and extract the whole zip.
5. Close the game, turn the treadmill on, close the iFit app, and double-click `Install.cmd`. It finds the game, installs the mod, the
   [bridge](../../bridge/README.md) and the course builder, and looks for your treadmill. It does not move the belt.
   - Windows warns about it, because it is not signed? Choose "More info" and "Run anyway".
   - It does not find the game? Paste the path of the game's folder when it asks.
   - No treadmill, or to try the mod first? Type S to skip that, and see "Simulated treadmill" below.
6. Start the game with `skse64_loader.exe` and load your game. A message says that SkyRun is loaded. If not, see
   [Troubleshooting](#troubleshooting).
7. If you skipped the treadmill, run `Install.cmd` again later, or press **F7** for the mod's menu and set the address under Bridge, "Treadmill address".

Made for Skyrim 1.7.104 with SKSE 2.3. Not for Skyrim VR, nor the 2011 edition.

Not compatible with True Directional Movement, which also takes over the camera. Mods that change how fast you walk or
run are fine: measure the speeds again.

To update, run the new version's `Install.cmd`. Your settings, activities and own courses stay. To remove the mod, run `Uninstall.cmd`.
To change the mod or use the newest source, see [Build it yourself](#build-it-yourself).

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection. Stand on the treadmill and put the safety key on.
2. Start the game with `skse64_loader.exe` and load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand on level, open ground, put your weapon away, and choose Options, "Measure the speeds" in the menu (F7). Your
   character walks and runs for half a minute.
4. Stand somewhere open and press **Home**. Wait until the screen no longer says it is connecting.
5. Start the belt from the treadmill's console at a slow walk. Your character walks too.
6. Steer with the camera, or press **Delete** for the autopilot, which follows the road.
7. **To finish,** stop the belt from the console, and press **Home** again. That ends the session, and saves it if you moved for a minute or
   more: see [Activities](#activities).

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
its settings, such as the treadmill's address and speed smoothing. They are saved in `config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and run `treadmill-bridge.exe` in
`%LOCALAPPDATA%\Treadmill Bridge`, or `bridge\start.ps1` if you built the mod yourself.

## Courses and autopilot

### Walk a course

1. Press **F7** for the menu and choose Courses.
2. Choose a course. You are taken to its start, as after fast travel.
3. Press **Delete** if the autopilot is off: choosing a course does not turn it on. Without it, you steer to each waypoint yourself.
4. Press **Home** if you are not following the treadmill yet, and start the belt.
5. At the end, a message says that the course is finished. Stop the belt from the console, and press **Home**.

If you stop halfway, the course is listed with "Resume" the next time.

### What the menu offers

- **Courses** in the menu takes you to the start and follows its waypoints. There are 13, from 0.5 to 5.7 miles, nearly all
  on roads, such as Riverwood to Whiterun and the Seven Thousand Steps. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next waypoint, or to the marker you set on the map. With neither, it follows the road
  you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to roads and paths even if that is longer, and *Direct* goes the shortest
  way that can be walked. It never jumps down from a ledge.
- **Show the path:** dots on the ground show where the autopilot is going, and a gold diamond marks the next waypoint.
- **Places** in the menu takes you to a town, a city or a landmark. Its cell loads as after fast travel.
- **Camera** in the menu: look around on autopilot, **only in third person** (F switches the view). Every so often the camera glances to a side or up, for a few
  seconds; all of that can be changed. Move the camera yourself to take over. With "Look at sights" on, it often picks one of
  37 landmarks nearby, such as Dragonsreach, instead.
- **Wander** sends the autopilot to one random place after another.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".
Changing the time can upset quests that wait for a certain hour.

The autopilot works outdoors only. The five walled cities are worlds of their own, so walk through the gate yourself. It does
not watch for wolves. To add courses, use the course builder below, or put the files in `Documents\My Games\Skyrim Special Edition\SkyRun\Courses`. They
are in [GTBikeV](https://github.com/gtbikev/courses)'s format, with positions as the console's `getpos` shows them.

### Make your own courses

The game need not run for this.

1. Open the folder `Documents\My Games\Skyrim Special Edition\SkyRun` and double-click **Course builder**, which the installer put there. A
   black window opens, and then a map in your browser, after a few seconds. If the browser stays closed, open the address that the black
   window shows.
2. Zoom in with the wheel on where you want to walk, or type a place in **Go to**. Drag the map to move it.
3. **Click** the map to set the start. It goes to the nearest road, or to other ground that can be walked on if there is none; hold **Alt**
   to place it exactly there.
4. **Click** on for each waypoint, up to the end. A line shows the way that the autopilot will take between them.
5. Correct it: **drag** a waypoint to move it, or the line to add one between. **Delete** removes the chosen waypoint, and **Ctrl+Z**
   undoes.
6. To end where you began, press **Loop**, or **Out and back** for the same way back.
7. Look for **red** parts, which the autopilot cannot walk, and **orange** ones, which may go wrong: the list on the right says why. Move or
   add a waypoint there.
8. Set your speed at the bottom, to see how long the course takes, how far it is and how steep.
9. Type a **Name** on the right, and a description if you like, and press **Save**.
10. In the game, open Courses in the menu (F7). Your course is in the list, also if the game was already running. [Walk it](#walk-a-course)
    like any other.
11. Close the black window to quit the builder. Save first.

**To change or delete a course:**

1. Press **Open…** and choose one of your courses, or press **Delete** beside it, which moves it to the Recycle Bin.
2. Or choose one of the courses that come with the mod. It opens as a copy. The installer writes the originals again, so those cannot be
   changed.
3. Change it, and press **Save**.
4. In the game, start it again rather than resuming it, if you had not finished it.

**Good to know:**

- The map shows the ground from above, with roads in yellow. Ground that cannot be walked on is a little darker. Buildings are not drawn, and the five walled
  cities are worlds of their own.
- The line is the way that the autopilot will take, with the same setting for *Roads* or *Direct*. **Red** means that it cannot get there, and
  **orange** that you should look at the note in the list, such as that it goes through water.
- A leg can also be *Straight*: choose the waypoint in the list. Then the autopilot goes around nothing.
- **Running is faster in the game than on the belt**, so a course is then shorter on the belt than in the game. The builder shows both.
- The builder is a web server for your own computer only: nothing goes to the internet.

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

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes, which can take a
   few minutes, saves the one that works and turns on "Allow incline control". Or enter the code yourself. Start with a low "never above".
   Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Skyrim is much steeper than Los Santos, so the treadmill is often at your limit. Lower "Hill strength" if that is too much.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in
  `Documents\My Games\Skyrim Special Edition\SkyRun\SkyRunConfig.ini`. Close the game before editing it.
- The bridge's own settings are in `config.local.toml`, which the Bridge menu changes. It is in `%LOCALAPPDATA%\Treadmill Bridge`, or in
  this project's `bridge` folder if you built the mod yourself.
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
- **It does not look around:** that works only on autopilot, in third person (F by default) and with the belt moving.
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
6. In third person, the camera stays behind the character on autopilot, looks around without jerks, and gives control back.
7. Jumping to a place and starting a course do not drop the character through the ground.
8. Typing the treadmill's address does nothing in the game.
9. Loading another saved game while walking stops the walk, and nothing of the mod stays behind.
10. Wolves and bandits ignore you while following, also in the middle of a fight, and notice you again afterwards.
11. With "Can't be hurt" on, a fall does no harm while following, and does again afterwards.
12. The slope on screen makes sense on a hill, and is about 0 on a bridge.
13. The course builder's map and places fit the game, and a course made with it goes where its line went.

## How it knows the roads

The mod reads the navigation meshes that Skyrim's own people walk on from the game's plugin files, without changing them:
`Skyrim.esm`, and then every other active plugin in load order, so roads changed by a mod count too. Outdoors that is over
2 million triangles, of which 52,000 are marked as road. Reading them takes about a second, on another thread, the first time you
use the autopilot in a world, and takes some memory. `Core/NavMap.cpp` has the format, and the tests walk every course
on the installed game's map.

The course builder uses the same code, and draws the land from the heights in the same files (`src/CourseBuilder/Terrain.h` has the format). It takes the active
plugins from the game's `Plugins.txt`. The rest of it is in [`mods/shared/course-builder`](../shared/course-builder), and works in metres. To try it without your
own files: `build\course-builder.exe --folder <any folder>`.

## Build it yourself

Instead of downloading a release. First install what the game needs, as in [Setup](#setup).

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later, and [Visual Studio](https://visualstudio.microsoft.com/) with
   "Desktop development with C++", which builds the mod.
2. Find your treadmill's address, such as `AA:BB:CC:DD:EE:FF`. Turn the treadmill on, close the iFit app, open PowerShell in this project's
   `bridge` folder and run:

   ```powershell
   dotnet run --project src\IFit.Cli -- scan
   ```

   Without a treadmill, or to try the mod first, skip this: see "Simulated treadmill" under [Play](#play).
3. Close the game, open PowerShell in this folder (`mods\skyrim`) and run:

   ```powershell
   .\deploy.ps1
   ```

   It builds the bridge, the mod and the course builder, and installs them. The first time, it downloads and compiles libraries, which takes several minutes.
   - The game is elsewhere? Add `-SkyrimDir "<the folder with SkyrimSE.exe>"`.
   - It says that the bridge is running? Press **End** to stop it, and run it again.
   - PowerShell says that running scripts is disabled? Use `powershell -ExecutionPolicy Bypass -File .\deploy.ps1`.
4. Press **F7** for the mod's menu, choose Bridge, "Treadmill address", and type the address. If you have set up the bridge before, for
   another mod, it is there already.

After you update this project, or move its folder, run `deploy.ps1` again.

## Tests

```powershell
.\build.ps1 -Test
```

The tests of the real map need the game; set `SKYRIM_DIR` if it is not in Steam's usual folder. To include the test that starts
and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`.

## Libraries

[CommonLibSSE-NG](https://github.com/alandtse/CommonLibSSE-NG), which finds the way into the game, is under the GPL 3 or later,
with exceptions for modding. So the GPL applies to the `SkyRun.dll` in the releases, whose source is this repository at the release's tag, and to any that you
give to others. Building it for yourself asks nothing of you. The course builder does not contain it. The others are Dear ImGui, nlohmann/json, cpp-httplib (only in the course builder), zlib, spdlog, rapidcsv, Xbyak and DirectXTK.
