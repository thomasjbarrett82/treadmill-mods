# CyberRun: Cyberpunk 2077

Walk or run on a treadmill to move your character in **Cyberpunk 2077**.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves V at the matching pace: a walk up to 4.0 mph, a
jog from 4.1 and a sprint from 8. Steer with the mouse, or let the autopilot follow a course, your map marker or the
pavement. Sessions are saved as FIT and TCX files. It is the Cyberpunk version of [GTRunV](../gta5/README.md),
[GTRunIV](../gta4/README.md) and [SkyRun](../skyrim/README.md).

> **Tested in the game** on 2026-12-31. After a change or a game update, see [To check in the game](#to-check-in-the-game), and **save your
> game first**.

**Step by step:** [Setup](#setup) · [Play](#play) · [Walk a course](#walk-a-course) · [Make your own courses](#make-your-own-courses)

## Setup

1. Install [RED4ext](https://github.com/wopss/RED4ext/releases) 1.32 or later: unzip it into the game's folder.
2. Install [Cyber Engine Tweaks](https://github.com/maximegmd/CyberEngineTweaks/releases) 1.40 or later: unzip it into the game's folder
   too.
3. Start the game once. Cyber Engine Tweaks asks for a key for its own window: **do not choose Home, End, Delete or F7**, which this mod
   uses. Close the game again.
4. Install [Microsoft's Visual C++ runtime](https://aka.ms/vc14/vc_redist.x64.exe), if you do not have it. The installer checks.
5. Download `CyberRun-<version>.zip` from the [releases](https://github.com/thomasjbarrett82/treadmill-mods/releases?q=cyberpunk) and extract the whole zip.
6. Close the game, turn the treadmill on, close the iFit app, and double-click `Install.cmd`. It finds the game, installs the mod, the
   [bridge](../../bridge/README.md) and the course builder, and looks for your treadmill. It does not move the belt.
   - Windows warns about it, because it is not signed? Choose "More info" and "Run anyway".
   - It does not find the game? Paste the path of the game's folder when it asks.
   - No treadmill, or to try the mod first? Type S to skip that, and see "Simulated treadmill" below.
7. Load your game. A message says that CyberRun is loaded. If not, see [Troubleshooting](#troubleshooting).
8. If you skipped the treadmill, run `Install.cmd` again later, or press **F7** for the mod's menu and set the address under Bridge, "Treadmill address".

Made for Cyberpunk 2077 2.51, with or without Phantom Liberty. Finish the first act before you go far: until then the game keeps you in
Watson.

To update, run the new version's `Install.cmd`. Your settings, activities and own courses stay. To remove the mod, run `Uninstall.cmd`.
To change the mod or use the newest source, see [Build it yourself](#build-it-yourself).

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection. Stand on the treadmill and put the safety key on.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. Stand on a pavement and press **Home**. Wait until the screen no longer says it is connecting.
4. Start the belt from the treadmill's console at a slow walk. Your character walks too.
5. Steer with the mouse, or press **Delete** for the autopilot, which follows the pavement.
6. **To finish,** stop the belt from the console, and press **Home** again. That ends the session, and saves it if you moved for a minute or
   more: see [Activities](#activities).

To try it without the treadmill, turn on "Simulated treadmill" under Bridge in the menu. It speeds up to 9 mph over 30
seconds, slows down, pauses, walks, loses its signal, and repeats.

| Key | What it does |
|---|---|
| Home | Follow the treadmill, or stop following |
| Delete | Autopilot on or off |
| F7 | Menu |
| End | Stop following, and quit the bridge. Home starts it again |

In the menu, use the number pad: 8 and 2 move, 4 and 6 change a value, 5 chooses and 0 goes back. The arrow keys, Enter and
Backspace work too, but the game sees every key you press, so prefer the number pad. Nothing can be typed in the menu for the same reason:
copy an address or a code first, and choosing the item pastes it.

While the belt is stopped you have your normal controls back. **Opening the game's own menus pauses the character, not the
belt.** So does switching to another window.

**Nobody sees you**, enemies and police included, from when you press Home until you stop following, and **nothing can hurt
you** or throw you over, because the traffic does not stop for the autopilot. Both work while the belt is stopped too, and both can be turned off under
Options. Turn them off to fight on your walk.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, as in the other mods.
"Running speeds" under Options makes them match too. The speed, pace and distance on screen are always the treadmill's.

### How it moves you

The mod plays the game as you would: it holds down W, and left Shift for a sprint, and on autopilot it turns with the mouse. It
sets how fast that is by changing V's top speed, the same way the game does. So:

- If you have other keys for forward or sprint, set them in the menu under Options, Keys.
- The autopilot needs a second or two to learn your mouse's sensitivity. Until then it may turn too slowly or a little too far.
- The keys are let go when the game loses the keyboard or stops responding.

## The bridge

The mod starts the bridge with your game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and run `treadmill-bridge.exe` in
`%LOCALAPPDATA%\Treadmill Bridge`, or `bridge\start.ps1` if you built the mod yourself.

## Courses and autopilot

### Walk a course

1. Press **F7** for the menu and choose Courses.
2. Choose a course. You are taken to its start.
3. Press **Delete** if the autopilot is off: choosing a course does not turn it on. Without it, you steer to each waypoint yourself.
4. Press **Home** if you are not following the treadmill yet, and start the belt.
5. At the end, a message says that the course is finished. Stop the belt from the console, and press **Home**.

If you stop halfway, the course is listed with "Resume" the next time.

### What the menu offers

- **Courses** in the menu takes you to the start and follows its waypoints. There are 14, from 0.7 to 5.6 miles, such as Japantown
  Nights and Across Night City. All but one keep to pavements and crossings nearly all the way. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next waypoint, or to the pin you set on the map. With neither, it follows the street
  you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Pavements* keeps to pavements, crossings and footpaths even if that is longer. Some streets, mostly
  outside the middle of the city, have no pavement: there it walks along the edge of the road. *Direct*
  goes the shortest way, also along roads.
- **Show the path:** dots on the ground show where the autopilot is going, and a yellow diamond marks the next waypoint.
- **Places** in the menu takes you to one of 55 spots in the city and the Badlands.
- **Camera** in the menu: "Smooth turns on autopilot" keeps the view calm while V steps aside for people, and follows a corner gently. Look
  around on autopilot is off until you turn it on. Every so often V glances to a side or up for a few
  seconds and walks straight on; all of that can be changed. With "Look at sights" on, it often picks one of 20 landmarks nearby that is
  not hidden, such as Arasaka Tower, instead. Moving the mouse up or down brings the view back to the front.
- **Wander** sends the autopilot to one random place after another.

A pin does not say how high it is. Where streets lie above each other, the autopilot may go to the wrong one. It ends at the
street nearest to the pin, and says how far that is.

It steps aside for what is in the way, such as people, cars and barriers. If it gets stuck all the same, it asks the game for a way around, and
after about 16 seconds hops a few metres ahead. It does not wait for traffic or traffic lights. In a dense crowd it may still brush against someone.
If the game takes no keys, as may happen while a Windows setting is open above it, the autopilot waits, and says so.

**World** in the menu sets the weather and the time of day. Changing the time can upset quests that wait for a certain hour.

### Make your own courses

The game need not run for this.

1. Open the folder `Documents\CyberRun` and double-click **Course builder**, which the installer put there. A black window opens, and then a
   map in your browser, after a few seconds. If the browser stays closed, open the address that the black window shows.
2. Zoom in with the wheel on where you want to walk, or type a place in **Go to**. Drag the map to move it.
3. **Click** the map to set the start. It goes to the nearest pavement; hold **Alt** to place it exactly there.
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

- The yellow lines are pavements and footpaths, fainter where they go under something. Buildings are drawn as the game's own map has them, without their
  passages.
- **Where streets lie above each other**, a new waypoint takes the level nearest in height to the one before it. Choose the waypoint in the list to pick
  another level.
- The line is the way that the autopilot will take, with the same setting for *Pavements* or *Direct*. **Red** means that it cannot get there, and
  **orange** that you should look at the note in the list, such as that it goes along a highway. If a way is much longer than you expect, the short one
  may have no pavement: add a waypoint on it. A leg can also be *Straight*: then the autopilot goes around nothing.
- **Running is faster in the game than on the belt**, so a course is then shorter on the belt than in the game. The builder shows both.
- The builder is a web server for your own computer only: nothing goes to the internet.

You can also write courses by hand, or get them from others: put the files in `Documents\CyberRun\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s
format, with positions in metres as Cyber Engine Tweaks shows them.

## Activities

Each session with a minute or more of movement is saved to `Documents\CyberRun\Activities` when you stop following, and once a
minute until then. Distance and speed are the treadmill's. The route is the one you took in the game, placed on the Pacific Ocean.

Each session is saved as both FIT and TCX. Import only one of the two, or the app may count the session twice.
Calories are the treadmill's own estimate; if it reports none, they are 0 in the TCX file, which requires them.
The FIT file also has the total ascent at the treadmill's incline, if it reports that. The altitude is the game's.

The bridge does the recording, so a walk is also saved if the game crashes. If you restart the bridge during a walk, the
rest becomes a second activity, and the distance on screen starts again from 0. Loading a saved game ends the session.

**Files older than 30 days are deleted for good** when the bridge starts. To keep one, rename it or move it elsewhere.

## Incline control

**This moves the treadmill.** It is off until you turn it on in two places:

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes, which can take a
   few minutes, saves the one that works and turns on "Allow incline control". Or paste the code yourself. Start with a low "never above".
   Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Most of the city is flat. North Oak and the way up to the dam are not.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\CyberRun\CyberRunConfig.ini`. Close the game
  before editing it.
- The bridge's own settings are in `config.local.toml`, which the Bridge menu changes. It is in `%LOCALAPPDATA%\Treadmill Bridge`, or in
  this project's `bridge` folder if you built the mod yourself.
- The mod means to leave nothing in your saved games. Stop following before you save, to be sure.

## Troubleshooting

The mod's logs are in `Documents\CyberRun`.

- **Nothing at all on the screen:** see `bin\x64\plugins\cyber_engine_tweaks\cyber_engine_tweaks.log` and `mods\CyberRun\CyberRun.log`
  beside it, in the game's folder.
- **"The plugin CyberRun.dll is not loaded":** see `red4ext\logs\red4ext.log` in the game's folder.
- **After a game update:** RED4ext and Cyber Engine Tweaks need new versions, and the mod must be built again for the new version of
  RED4ext's SDK (`GIT_TAG` in `CMakeLists.txt`).
- **The mod says that it has stopped:** the reason is on the screen or in `errors.log`. Restart the game.
- **V does not move although the screen says "Walk":** the game's key for forward is not W. Set it under Options, Keys.
- **The autopilot gets stuck, turns wildly or walks at the wrong speed:** `autopilot.log` records where it was going, the speeds and what it
  has learnt about the mouse, every second. The previous session's is `autopilot.old.log`.
- **The bridge does not start or stops:** the reason is on the screen and in `bridge.log`. If you started it yourself, check
  that `port` in its config matches the one in the Bridge menu.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).

## To check in the game

With "Simulated treadmill" on, and the real belt off, in a saved game you can lose:

1. The welcome message shows, and the menu opens and works with the number pad.
2. V walks, jogs and sprints at a steady speed, and stops when the signal is lost. `autopilot.log` shows the wanted and the real speed.
3. Sprinting works with the game's sprint set to "hold" and to "toggle". Below 8 mph, V goes back to a jog, and then to a walk.
4. Your normal controls and speed are back when the belt stops and when you stop following.
5. The autopilot turns smoothly, without swinging from side to side, also with another mouse sensitivity.
6. The dots lie on the pavement, and stay in place when you turn the camera. The autopilot gets through a whole course.
7. Jumping to a far place does not drop V through the ground.
8. Keys are let go when you open the map, the phone, a shard or Cyber Engine Tweaks, sit in a car, or switch windows.
9. A pin on the map leads the autopilot there, also one on an upper level.
10. Loading another saved game while walking stops the walk, and V can be hurt and seen again.
11. Enemies ignore you while following, and notice you again afterwards. A car does no harm, and does not throw V over.
12. Weather and time of day change, and the weather can be given back to the game.
13. With "Look around on autopilot" on, V glances aside and still walks straight on, the view does not jerk, and V's arms look right. The
    view is in front again after moving the mouse, in menus and cars, and when the autopilot stops. If the game turns out to walk where the
    camera looks, the mod says so and stops glancing; `autopilot.log` has the angles.
14. The landmarks are where the mod looks.
15. The slope on screen makes sense on the way up to North Oak, and is about 0 on a bridge.
16. The autopilot goes around people and a car on a crossing, and does not weave where nothing is in the way. `autopilot.log` says what it steps
    aside for. The view stays calm in a crowd, and still follows corners.
17. If the game takes no keys while its window is in front, the autopilot waits and says so, and walks on normally afterwards.
18. The course builder's map and places fit the game, and a course made with it goes where its line went.

## How it knows the pavements

The mod reads the lanes that the game's own crowds and cars follow from the game's archives, without changing them: over 31,000,
of which nearly 800 km are pavement. Where they meet is in the same files. If you have Phantom Liberty, its version is read, which also
has Dogtown. Reading them takes about a second, on another thread, the first time you follow the treadmill. `Core/Archive.cpp` and
`Core/WalkMap.cpp` have the formats.

The course builder draws its map from the models and data of the game's own 3D map: `src/CourseBuilder/City.cpp` has those formats. Where each district lies
was measured in version 2.51, so if buildings are in the wrong place after a game update, look there.

## How it is put together

Scripts in Cyber Engine Tweaks can reach the game but not the bridge, and a RED4ext plugin the other way round, so there are both:

- `CyberRun.dll`, the plugin, has all the logic. It has one function, `CyberRun_Tick`, which takes the state of the game
  and answers with what to do and show, as JSON (`Core/Frame.h`).
- `lua/`, the script, calls it in every frame. `game.lua` reads and changes the game, and `draw.lua` draws.

The course builder is a program of its own that uses the mod's code for the map and the way. `src/CourseBuilder` reads and draws the city; the rest, with the
page, is in [`mods/shared/course-builder`](../shared/course-builder), which the other mods use too. To try it without your own files:
`build\course-builder.exe --folder <any folder>`.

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
3. Close the game, open PowerShell in this folder (`mods\cyberpunk`) and run:

   ```powershell
   .\deploy.ps1
   ```

   It builds the bridge, the mod and the course builder, and installs them. The first time, it downloads and compiles libraries, which takes several minutes.
   - The game is elsewhere? Add `-GameDir "<the folder that has bin\x64\Cyberpunk2077.exe>"`.
   - It says that the bridge is running? Press **End** to stop it, and run it again.
   - PowerShell says that running scripts is disabled? Use `powershell -ExecutionPolicy Bypass -File .\deploy.ps1`.
4. Copy the treadmill's address (Ctrl+C). In the game, press **F7** for the mod's menu, and under Bridge choose "Treadmill address", which
   pastes it. If you have set up the bridge before, for another mod, it is there already.

After you update this project, or move its folder, run `deploy.ps1` again.

## Tests

```powershell
.\build.ps1 -Test
```

The tests run the plugin's code and the real script against a small stand-in for the game (`tests/fakegame.lua`). Those of the real map
need the game; set `CYBERPUNK_DIR` if it is not in Steam's usual folder. To include the test that starts and stops the real
bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`. `-NoPlugin` leaves out the plugin itself, which makes the build faster.

## Libraries

[RED4ext.SDK](https://github.com/wopss/RED4ext.SDK), nlohmann/json and cpp-httplib (only in the course builder), all under the MIT licence, and zlib (also only there), under its own. The tests also use LuaJIT.
