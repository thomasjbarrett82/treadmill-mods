# GTRunIV: Grand Theft Auto IV

Walk or run on a treadmill to move your character in **GTA IV: The Complete Edition**.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course or your
map waypoint. Sessions are saved as FIT and TCX files. It is the GTA IV version of [GTRunV](../gta5/README.md).

> **Tested in the game** on 2026-12-30. After a change or a game update, see [To check in the game](#to-check-in-the-game).

**Step by step:** [Setup](#setup) · [Play](#play) · [Walk a course](#walk-a-course) · [Make your own courses](#make-your-own-courses)

## Setup

1. Install [ScriptHookDotNet 1.7.1.8](https://github.com/Tomasak/scripthookdotnet/releases), the version for the Complete Edition: put
   `aCompleteEditionHook.asi`, `ScriptHook.dll` and `ScriptHookDotNet.asi` in the game's `GTAIV` folder, the one with `GTAIV.exe`.
2. Make sure that there is an ASI loader in that folder too. FusionFix includes one.
3. Download `GTRunIV-<version>.zip` from the [releases](https://github.com/thomasjbarrett82/treadmill-mods/releases?q=gta4) and extract the whole zip.
4. Close the game, turn the treadmill on, close the iFit app, and double-click `Install.cmd`. It finds the game, installs the mod, the
   [bridge](../../bridge/README.md) and the course builder, and looks for your treadmill. It does not move the belt.
   - Windows warns about it, because it is not signed? Choose "More info" and "Run anyway".
   - It does not find the game? Paste the path of the game's folder when it asks.
   - No treadmill, or to try the mod first? Type S to skip that, and see "Simulated treadmill" below.
5. Load your game. A message says that GTRunIV is loaded. If not, see [Troubleshooting](#troubleshooting).
6. If you skipped the treadmill, run `Install.cmd` again later, or press **F9** for the mod's menu and set the address under Bridge, "Treadmill address".

Made for GTA IV 1.2.0.59 with FusionFix.

To update, run the new version's `Install.cmd`. Your settings, activities and own courses stay. To remove the mod, run `Uninstall.cmd`.
To change the mod or use the newest source, see [Build it yourself](#build-it-yourself).

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection. Stand on the treadmill and put the safety key on.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand at the start of a long, straight, level street, and choose Options, "Measure the speeds" in the menu (F9). Your
   character walks and runs for half a minute. Until then, its speed is a guess from GTA V.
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
keys, Enter and Backspace work too, but the up arrow also takes out your phone.

While the belt is stopped you have your normal controls back. While it is moving you, people ignore you and you
cannot get a wanted level; both can be turned off in the menu.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, as in the GTA V mod.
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

- **Courses** in the menu takes you to the start and follows its checkpoints. There are 10, from 0.5 to 3.3 miles, all on
  streets. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next checkpoint, or to the waypoint you set on the map. With neither, it just
  follows the road you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to the road's edge, *Sidewalks* uses them where there are any and the
  road's edge elsewhere, and *Direct* goes the shortest way over any ground.
- **Use crosswalks:** on sidewalks, it crosses streets at a crosswalk if there is one within a short detour. It does not
  wait for the lights.
- **Path on the minimap:** blue dots show where the autopilot is going. Turn it off in the menu.
- **Places** in the menu takes you to one of 53 named spots around the city.
- **Camera** in the menu: look around on autopilot. Every so often the camera glances to a side or up, for a few seconds;
  all of that can be changed. Move the camera yourself to take over. **Distance** sets how close it is to your character,
  or makes it first person. There the mouse turns the view without taking over, and it looks ahead again a few seconds after you stop.
  With "Look at sights" on, it often picks one of 31 landmarks nearby, such as the Statue of Happiness, instead. It cannot
  tell whether a building is in the way.
  If it does not look around, `Documents\Rockstar Games\GTA IV\GTRunIV\camera.log` shows why.
- **Wander** sends the autopilot to one random street corner after another, on the island you are on.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".

**Islands that the story has not opened yet** give you a wanted level, and their bridges are blocked. "No wanted level" helps
only while the treadmill is moving you.

The autopilot does not watch for traffic. To add courses, use the course builder below, or put the files in
`Documents\Rockstar Games\GTA IV\GTRunIV\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s format.

### Make your own courses

The game need not run for this.

1. Open the folder `Documents\Rockstar Games\GTA IV\GTRunIV` and double-click **Course builder**, which the installer put there. A black
   window opens, and then a map in your browser, after a few seconds. If the browser stays closed, open the address that the black window
   shows.
2. Zoom in with the wheel on where you want to walk, or type a place in **Go to**. Drag the map to move it.
3. **Click** the map to set the start. It goes to the nearest road; hold **Alt** to place it exactly there.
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
- The line is the way that the autopilot will take, along the middle of the road: in the game it keeps to the edge or the sidewalk. **Orange** means that
  you should look at the note in the list, such as that it goes along a highway, or far from any road.
- A leg can also be *Straight*: choose the waypoint in the list. Then the autopilot goes around nothing.
- **Running is faster in the game than on the belt**, so a course is then shorter on the belt than in the game. The builder shows both.
- Buildings and land are drawn as plain boxes.
- The builder is a web server for your own computer only: nothing goes to the internet.

## Activities

Each session with a minute or more of movement is saved to
`Documents\Rockstar Games\GTA IV\GTRunIV\Activities` when you stop following, and once a minute until then.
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
most every 3 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\Rockstar Games\GTA IV\GTRunIV\GTRunIVConfig.ini`.
  Close the game before editing it.
- The bridge's own settings are in `config.local.toml`, which the Bridge menu changes. It is in `%LOCALAPPDATA%\Treadmill Bridge`, or in
  this project's `bridge` folder if you built the mod yourself.

## Troubleshooting

- **No message when the game loads:** look in `ScriptHookDotNet.log` in the game folder.
- **After loading a saved game:** the mod starts again and goes on following the treadmill, as a new activity. Choose your course again
  from the menu. If the menu does not open either, look in `ScriptHookDotNet.log`: after `SCRIPTS TERMINATED!` the script should start again.
- **The mod stops or its menu closes by itself:** look in `Documents\Rockstar Games\GTA IV\GTRunIV\errors.log`. To start the mod
  again, open ScriptHookDotNet's console and type `reloadscripts`.
- **The number pad does nothing in the menu:** turn Num Lock on.
- **The character is faster or slower than it should be:** measure the speeds again. `speeds.csv` in the `GTRunIV` folder has the results.
- **The autopilot gets stuck or goes round in circles:** `autopilot.log` in the same folder records where it was going, every
  second. The previous session's is `autopilot.old.log`.
- **The bridge does not start or stops:** the reason is on the screen and in `bridge.log` in the same folder. If you started it
  yourself, check that `port` in its config matches the one in the Bridge menu.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).

## To check in the game

With "Simulated treadmill" on, and the real belt off:

1. The welcome message shows, and the menu opens and works with the number pad.
2. "Measure the speeds" gives sensible speeds, and does not say that the character fails to slow down.
3. The character walks, jogs and sprints smoothly, and stops when the signal is lost.
4. The autopilot follows sidewalks and crosswalks, and gets through a whole course.
5. The camera looks around without jerks, stays with the character, and gives control back. In first person, the mouse turns the view, and the
   character's head does not show, also in a sprint.
6. Jumping to a place does not drop the character through the ground.
7. Typing the treadmill's address does not move the character.
8. The course builder's map and places fit the game, and a course made with it goes where its line went.

## How it knows the roads

Scripts cannot ask GTA IV which roads lead where, so the mod reads them from the game's own `pc\data\cdimages\paths.img`, without
changing it. That is an unencrypted version 3 IMG archive of 64 `.nod` files. Each has a 16-byte header (nodes, road nodes,
other nodes, links), then 32 bytes for each node and 8 for each link. Positions are in eighths of a metre, heights in 64ths. The nodes that are not roads are the crosswalks. `RoadFile.cs` has the
details, and the tests check every course against the installed game.

The course builder uses the same code, and draws the land and buildings from two kinds of plain files in `pc\data\maps`: `.ide`, which has the size of each
model, and `.wpl`, which has where each one stands (`src/CourseBuilder/City.cs`). The rest of it is in
[`mods/shared/course-builder`](../shared/course-builder).

## Build it yourself

Instead of downloading a release. First install what the game needs, as in [Setup](#setup).

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later.
2. Find your treadmill's address, such as `AA:BB:CC:DD:EE:FF`. Turn the treadmill on, close the iFit app, open PowerShell in this project's
   `bridge` folder and run:

   ```powershell
   dotnet run --project src\IFit.Cli -- scan
   ```

   Without a treadmill, or to try the mod first, skip this: see "Simulated treadmill" under [Play](#play).
3. Close the game, open PowerShell in this folder (`mods\gta4`) and run:

   ```powershell
   .\deploy.ps1
   ```

   It builds the bridge, the mod and the course builder, and installs them.
   - The game is elsewhere? Add `-GtaDir "<the folder with GTAIV.exe>"`.
   - It says that the bridge is running? Press **End** to stop it, and run it again.
   - PowerShell says that running scripts is disabled? Use `powershell -ExecutionPolicy Bypass -File .\deploy.ps1`.
4. Press **F9** for the mod's menu, choose Bridge, "Treadmill address", and type the address. If you have set up the bridge before, for
   another mod, it is there already.

After you update this project, or move its folder, run `deploy.ps1` again.

## Tests

```powershell
dotnet test tests\GTRunIV.Core.Tests
dotnet test tests\CourseBuilder.Tests
```

The tests of the road map need the game; set `GTAIV_DIR` if it is not in Steam's usual folder. To include the test that starts
and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`.
