# Red Dead Run 2

Walk or run on a treadmill to move your character in **Red Dead Redemption 2's story mode**. Not for Red Dead Online.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 3.1 mph, a jog from 3.2 and a sprint from 8. Steer with the camera, or let the autopilot follow a course or your
map waypoint. Sessions are saved as FIT and TCX files. It is the Red Dead version of [GTRunV](../gta5/README.md).

> **Tested in the game** on 2026-12-31 and 2027-01-01, version 1.0.1491.50. After a change or a game update, see
> [To check in the game](#to-check-in-the-game).

**Step by step:** [Setup](#setup) · [Play](#play) · [Walk a course](#walk-a-course) · [Make your own courses](#make-your-own-courses)

## Setup

1. Install [Script Hook RDR2](http://www.dev-c.com/rdr2/scripthookrdr2/) by Alexander Blade: put `ScriptHookRDR2.dll` and `dinput8.dll` in
   the game's folder, the one with `RDR2.exe`. It must support your version of the game, or the game stops with "Unknown game version".
2. Install [ScriptHookRDR2DotNet-V2](https://github.com/Halen84/ScriptHookRDR2DotNet-V2/releases) 2.2.0: put `ScriptHookRDRDotNet.asi`,
   `ScriptHookRDRDotNet.ini` and `ScriptHookRDRNetAPI.dll` in the same folder.
3. Download `RedDeadRun2-<version>.zip` from the [releases](https://github.com/thomasjbarrett82/treadmill-mods/releases?q=rdr2) and extract the whole zip.
4. Close the game, turn the treadmill on, close the iFit app, and double-click `Install.cmd`. It finds the game, installs the mod, the
   [bridge](../../bridge/README.md) and the course builder, and looks for your treadmill. It does not move the belt.
   - Windows warns about it, because it is not signed? Choose "More info" and "Run anyway".
   - It does not find the game? Paste the path of the game's folder when it asks.
   - No treadmill, or to try the mod first? Type S to skip that, and see "Simulated treadmill" below.
5. Load your game. A message says that Red Dead Run 2 is loaded. If not, see [Troubleshooting](#troubleshooting).
6. If you skipped the treadmill, run `Install.cmd` again later, or press **F9** for the mod's menu and set the address under Bridge, "Treadmill address".

To update, run the new version's `Install.cmd`. Your settings, activities and own courses stay. To remove the mod, run `Uninstall.cmd`.
To change the mod or use the newest source, see [Build it yourself](#build-it-yourself).

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection. Stand on the treadmill and put the safety key on.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand with 200 m of level, empty ground ahead of you, and choose Options, "Measure the speeds" in the menu (F9). Your
   character walks and runs for 40 seconds. Until then, its speed is a guess.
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
| F9 | Menu |
| End | Stop following, and quit the bridge. Home starts it again |

In the menu, use the number pad with Num Lock on: 8 and 2 move, 4 and 6 change a value, 5 chooses and 0 goes back. The arrow
keys, Enter and Backspace work too.

While the belt is stopped you have your normal controls back. While it is moving you, people ignore you and you
cannot get a wanted level; both can be turned off in the menu.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, as in the GTA V mod.
"Measure the speeds" also sets where jogging begins: above the speed of the game's own full walk. The slowest walk is about 1.7 mph.
The speed, pace and distance on screen are always the treadmill's.

## The bridge

The mod starts the bridge with the game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and run `treadmill-bridge.exe` in
`%LOCALAPPDATA%\Treadmill Bridge`, or `bridge\start.ps1` if you built the mod yourself.

## Courses and autopilot

### Walk a course

1. Press **F9** for the menu and choose Courses.
2. Choose a course. You are taken to its start.
3. Press **Delete** if the autopilot is off: choosing a course does not turn it on. Without it, you steer to each waypoint yourself.
4. Press **Home** if you are not following the treadmill yet, and start the belt.
5. At the end, a message says that the course is finished. Stop the belt from the console, and press **Home**.

If you stop halfway, the course is listed with "Resume" the next time.

### What the menu offers

- **Courses** in the menu takes you to the start and follows its checkpoints. There are 10, from town to town. Their lengths are
  in straight lines, so the way is longer. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next checkpoint, or to the waypoint you set on the map. With neither, it just
  follows the road you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to roads and trails, and *Direct* goes the shortest way over any ground.
- **Path on the minimap:** a line shows where the autopilot is going. Turn it off in the menu.
- **Places** in the menu takes you to the road nearest to one of 35 towns, stations and ranches.
- **Camera** in the menu: look around on autopilot. Every so often the camera glances to a side or up, for a few seconds;
  all of that can be changed. Move the camera yourself to take over.
  With "Look at sights" on, it often picks one of 26 landmarks nearby instead. It works in first and third person.
  If it does not look around, `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\camera.log` shows why.
- **Wander** sends the autopilot to one random spot on the roads after another.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".

**Places that the story has not opened yet**, such as Blackwater and New Austin, can get you hunted or shot. "No wanted level"
helps only while the treadmill is moving you, and may not stop that.

The autopilot does not watch for wagons, trains or animals. To add courses, use the course builder below, or put the files in
`Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s format.

### Make your own courses

The game need not run.

1. Open the folder `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2` and double-click **Course builder**, which the installer put
   there. A black window opens, and then a map in your browser. If the browser stays closed, open the address that the black window shows.
2. Zoom in with the wheel on where you want to walk, or type a place in **Go to**. Drag the map to move it.
3. **Click** the map to set the start. It goes to the nearest road or trail; hold **Alt** to place it exactly there.
4. **Click** on for each waypoint, up to the end. A line shows the way that the autopilot will take between them.
5. Correct it: **drag** a waypoint to move it, or the line to add one between. **Delete** removes the chosen waypoint, and **Ctrl+Z**
   undoes.
6. To end where you began, press **Loop**, or **Out and back** for the same way back.
7. Look for **orange** parts: the list on the right says what to look at.
8. Set your speed at the bottom, to see how long the course takes, how far it is and how steep.
9. Type a **Name** on the right, and a description if you like, and press **Save**.
10. In the game, open Courses in the menu (F9). Your course is in the list, also if the game was already running. [Walk it](#walk-a-course)
    like any other.
11. Close the black window to quit the builder. Save first.

**To change or delete a course:**

1. Press **Open…** and choose one of your courses, or press **Delete** beside it, which moves it to the Recycle Bin.
2. Or choose one of the courses that come with the mod. It opens as a copy. The installer writes the originals again, so those cannot be
   changed.
3. Change it, and press **Save**.
4. In the game, start it again rather than resuming it, if you had not finished it.

**Good to know:**

- **Where roads lie above each other**, a new waypoint takes the level nearest in height to the one before it. Choose the waypoint in the list to pick
  another level.
- The line is about the way that the autopilot will take. In the game it plans far ways in stages, so it can choose another road; add waypoints to be sure.
  **Orange** means that you should look at the note in the list, such as that it goes far from any road.
- A leg can also be *Straight*: choose the waypoint in the list. Then the autopilot goes around nothing.
- **Running is faster in the game than on the belt**, so a course is then shorter on the belt than in the game. The builder shows both.
- The map has roads and the names of places, but no buildings or water.
- The builder is a web server for your own computer only: nothing goes to the internet.
- **If a mod or a game update changes the roads,** save the map again: in the game, press **F9** and choose Options, Advanced, "Save the map for the
  course builder". It takes some minutes, and waits while the autopilot is on. `map.log` in the `RedDeadRun2` folder lists the parts that the game did not load. The builder then uses that map instead of the one that comes with the mod.

## Activities

Each session with a minute or more of movement is saved to
`Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\Activities` when you stop following, and once a minute until then.
Distance and speed are the treadmill's. The route is the one you took in the game, placed on the Pacific Ocean.

Each session is saved as both FIT and TCX. Import only one of the two, or the app may count the session twice.
Calories are the treadmill's own estimate; if it reports none, they are 0 in the TCX file, which requires them.
The FIT file also has the total ascent at the treadmill's incline, if it reports that. The altitude is the game's.

The bridge does the recording, so a walk is also saved if the game crashes. If you restart the bridge during a walk, the
rest becomes a second activity, and the distance on screen starts again from 0.

**Files older than 30 days are deleted for good** when the bridge starts. To keep one, rename it or move it elsewhere.

## Incline control

**This moves the treadmill.** It is off until you turn it on in two places:

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes, which can take a
   few minutes, saves the one that works and turns on "Allow incline control". Or enter the code yourself. Start with a low "never above".
   Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\RedDeadRun2Config.ini`.
  Close the game before editing it.
- The bridge's own settings are in `config.local.toml`, which the Bridge menu changes. It is in `%LOCALAPPDATA%\Treadmill Bridge`, or in
  this project's `bridge` folder if you built the mod yourself.

## Troubleshooting

- **No message when the game loads:** look in `ScriptHookRDRDotNet.log` in the game folder.
- **The mod stops or its menu closes by itself:** look in `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\errors.log`. To start the mod
  again, press Insert, the script hook's reload key.
- **The number pad does nothing in the menu:** turn Num Lock on.
- **The character is faster or slower than it should be:** measure the speeds again. `speeds.csv` in the `RedDeadRun2` folder has the results.
- **The autopilot gets stuck or goes round in circles:** `autopilot.log` in the same folder records where it was going, every
  second. The previous session's is `autopilot.old.log`.
- **The bridge does not start or stops:** the reason is on the screen and in `bridge.log` in the same folder. If you started it
  yourself, check that `port` in its config matches the one in the Bridge menu.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).

## To check in the game

With "Simulated treadmill" on, and the real belt off. Save first, and keep a copy of your saves.

1. The welcome message shows, texts fit their boxes, and the menu works with the number pad. The game does not tell scripts how wide a text
   is, so `Core/TextLayout.cs` estimates it.
2. "Measure the speeds" gives sensible speeds, and does not say that the character fails to slow down. `speeds.csv` has the results.
3. The character walks, jogs and sprints smoothly, and stops when the signal is lost. Afterwards you can walk, run and get a wanted level as
   usual.
4. The autopilot stays on the road, also in bends, takes sensible turns, and gets through a whole course and to a waypoint far away,
   without stutter while "finding the way". `autopilot.log` shows each decision.
5. The line on the minimap follows the way, and the checkpoint shows on the map.
6. The camera looks around without jerks, also in first person, and gives control back. The game does not change to a cinematic view by itself.
7. Jumping to each place puts the character on a road, not in a building or through the ground.
8. Typing the treadmill's address does not move the character.
9. Horses, wagons, cutscenes and camps are left alone: the mod waits until you walk again.
10. The roads and places in the course builder fit the game, and a course made with it goes about where its line went.

## How it knows the roads

Scripts can ask the game for the points of its roads, but not for the links between them. So `Core/RoadGraph.cs` works
those out: two points are linked if they are at most 90 m apart, not steeper than a road, and no third point is nearer to both.
That can go wrong where two roads run close together, or across a narrow river.

Only the roads around the player are sure to be in memory. The mod asks for more, and walks towards a far destination in stages.

The positions of places, courses and sights are those of buildings, from the list in
[rdr3_discoveries](https://github.com/femga/rdr3_discoveries). Courses therefore count a checkpoint from 40 to 60 m away.

For the course builder, the mod goes through the map in squares and saves the points it finds (`Core/RoadSurvey.cs`, `Core/RoadBook.cs`), and the builder works out
the links in the same way. The map that comes with the mod is [`map/roads.txt`](map/README.md), which `deploy.ps1` installs as `roads.default.txt`;
one saved in the game is `roads.txt`, and goes first. The rest of the builder is in `src/CourseBuilder` and [`mods/shared/course-builder`](../shared/course-builder).

## Build it yourself

Instead of downloading a release. First install what the game needs, as in [Setup](#setup).

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later.
2. Find your treadmill's address, such as `AA:BB:CC:DD:EE:FF`. Turn the treadmill on, close the iFit app, open PowerShell in this project's
   `bridge` folder and run:

   ```powershell
   dotnet run --project src\IFit.Cli -- scan
   ```

   Without a treadmill, or to try the mod first, skip this: see "Simulated treadmill" under [Play](#play).
3. Close the game, open PowerShell in this folder (`mods\rdr2`) and run:

   ```powershell
   .\deploy.ps1
   ```

   It builds the bridge, the mod and the course builder, and installs them.
   - The game is elsewhere? Add `-RdrDir "<the folder with RDR2.exe>"`.
   - It says that the bridge is running? Press **End** to stop it, and run it again.
   - PowerShell says that running scripts is disabled? Use `powershell -ExecutionPolicy Bypass -File .\deploy.ps1`.
4. Press **F9** for the mod's menu, choose Bridge, "Treadmill address", and type the address. If you have set up the bridge before, for
   another mod, it is there already.

After you update this project, or move its folder, run `deploy.ps1` again.

## Tests

```powershell
dotnet test tests\RedDeadRun2.Core.Tests
dotnet test tests\CourseBuilder.Tests
```

They do not need the game. To include the test that starts and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of
`treadmill-bridge.exe`.
