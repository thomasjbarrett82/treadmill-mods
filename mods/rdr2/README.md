# Red Dead Run 2

Walk or run on a treadmill to move your character in **Red Dead Redemption 2's story mode**. Not for Red Dead Online.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course or your
map waypoint. Sessions are saved as FIT and TCX files. It is the Red Dead version of [GTRunV](../gta5/README.md).

> **Not tried in the game yet.** It builds against the script hook, and the parts that do not need the game are tested.
> Movement, the camera, the menu, the drawing and the roads have not been run. See [To check in the game](#to-check-in-the-game).

## Setup

Set up the [bridge](../../bridge/README.md) first. Then put these in the game's folder, the one with `RDR2.exe`:

1. [Script Hook RDR2](http://www.dev-c.com/rdr2/scripthookrdr2/) by Alexander Blade: `ScriptHookRDR2.dll` and `dinput8.dll`. It must
   support your version of the game, or the game stops with "Unknown game version".
2. [ScriptHookRDR2DotNet-V2](https://github.com/Halen84/ScriptHookRDR2DotNet-V2/releases) 2.2.0: `ScriptHookRDRDotNet.asi`,
   `ScriptHookRDRDotNet.ini`, `ScriptHookRDRNetAPI.dll`.

```powershell
.\deploy.ps1       # builds the bridge and the mod, and installs the mod; close the game first. Game elsewhere? Add -RdrDir
```

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand with 200 m of level, empty ground ahead of you, and choose Options, "Measure the speeds" in the
   menu (F9). Your character walks and runs for half a minute. Until then, its speed is a guess.
4. Stand somewhere open and press **Home**. Wait until the screen no longer says it is connecting.
5. Start the belt from the treadmill console at a slow walk.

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
The game plays animations at most 15% faster than normal, so near 4.0 mph the character may walk a little slower than the belt.
The speed, pace and distance on screen are always the treadmill's.

## The bridge

The mod starts the bridge with the game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `bridge\config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and use `bridge\start.ps1`. If you move this folder, run
`deploy.ps1` again.

## Courses and autopilot

- **Courses** in the menu takes you to the start and follows its checkpoints. There are 10, from town to town. Their lengths are
  in straight lines, so the way is longer. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next checkpoint, or to the waypoint you set on the map. With neither, it just
  follows the road you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to roads and trails, and *Direct* goes the shortest way over any ground.
- **Path on the minimap:** a line shows where the autopilot is going. Turn it off in the menu.
- **Places** in the menu takes you to the road nearest to one of 35 towns, stations and ranches.
- **Camera** in the menu: look around on autopilot. Every so often the camera glances to a side or up, for a few seconds;
  all of that can be changed. Move the camera yourself to take over.
  With "Look at sights" on, it often picks one of 26 landmarks nearby instead. Third person only.
  If it does not look around, `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\camera.log` shows why.
- **Wander** sends the autopilot to one random spot on the roads after another.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".

**Places that the story has not opened yet**, such as Blackwater and New Austin, can get you hunted or shot. "No wanted level"
helps only while the treadmill is moving you, and may not stop that.

The autopilot does not watch for wagons, trains or animals. To add courses, put the files in
`Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s format.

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

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes,
   which can take a few minutes, saves the one that works and turns on "Allow incline control". Or enter the code yourself.
   Start with a low "never above". Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\Rockstar Games\Red Dead Redemption 2\RedDeadRun2\RedDeadRun2Config.ini`.
  Close the game before editing it.
- The bridge's own settings are in `bridge\config.local.toml`, which the Bridge menu changes.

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

1. The welcome message shows, texts fit their boxes, and the menu works with the number pad. The game does not tell scripts
   how wide a text is, so `Core/TextLayout.cs` estimates it.
2. "Measure the speeds" gives sensible speeds, and does not say that the character fails to slow down. The speeds built in
   (3.4, 7.8 and 12.5 mph) are guesses.
3. The character walks, jogs and sprints smoothly, and stops when the signal is lost. Afterwards you can walk, run and
   get a wanted level as usual.
4. The autopilot follows the road, takes sensible turns, and gets through a whole course and to a waypoint far away. How long
   does "finding the way" take, and does the game stutter? `autopilot.log` shows each decision.
5. The line on the minimap follows the way, and the checkpoint shows on the map.
6. The camera looks around without jerks, and gives control back.
7. Jumping to each place puts the character on a road, not in a building or through the ground.
8. Typing the treadmill's address does not move the character.
9. Horses, wagons, cutscenes and camps are left alone: the mod waits until you walk again.

## How it knows the roads

Scripts can ask the game for the points of its roads, but not for the links between them. So `Core/RoadGraph.cs` works
those out: two points are linked if they are at most 90 m apart, not steeper than a road, and no third point is nearer to both.
That can go wrong where two roads run close together, or across a narrow river.

Only the roads around the player are sure to be in memory. The mod asks for more, and walks towards a far destination in stages.

The positions of places, courses and sights are those of buildings, from the list in
[rdr3_discoveries](https://github.com/femga/rdr3_discoveries). Courses therefore count a checkpoint from 40 to 60 m away.

## Tests

```powershell
dotnet test tests\RedDeadRun2.Core.Tests
```

They do not need the game. To include the test that starts and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of
`treadmill-bridge.exe`.
