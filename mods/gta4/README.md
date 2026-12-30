# GTRunIV: Grand Theft Auto IV

Walk or run on a treadmill to move your character in **GTA IV: The Complete Edition**.

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves your character at the matching pace: a walk
up to 4.0 mph, a jog from 4.1 and a sprint from 8. Steer with the camera, or let the autopilot follow a course or your
map waypoint. Sessions are saved as FIT and TCX files. It is the GTA IV version of [GTRunV](../gta5/README.md).

> **Not tried in the game yet.** It builds, and the parts that do not need the game are tested, including the road map.
> Movement, the camera, the menu and the drawing have not been run. See [To check in the game](#to-check-in-the-game).

## Setup

Set up the [bridge](../../bridge/README.md) first. You also need
[ScriptHookDotNet 1.7.1.8](https://github.com/Tomasak/scripthookdotnet/releases), the version for the Complete Edition.
Put `aCompleteEditionHook.asi`, `ScriptHook.dll` and `ScriptHookDotNet.asi` from it in the game's `GTAIV` folder, the one
with `GTAIV.exe`. It needs an ASI loader there too, which FusionFix includes.

Made for GTA IV 1.2.0.59 with FusionFix.

```powershell
.\deploy.ps1       # builds the bridge and the mod, and installs the mod; close GTA first. Game elsewhere? Add -GtaDir
```

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. **The first time:** stand at the start of a long, straight, level street, and choose Options, "Measure the speeds" in the
   menu (F9). Your character walks and runs for half a minute. Until then, its speed is a guess from GTA V.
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
keys, Enter and Backspace work too, but the up arrow also takes out your phone.

While the belt is stopped you have your normal controls back. While it is moving you, people ignore you and you
cannot get a wanted level; both can be turned off in the menu.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, as in the GTA V mod.
The speed, pace and distance on screen are always the treadmill's.

## The bridge

The mod starts the bridge with the game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `bridge\config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and use `bridge\start.ps1`. If you move this folder, run
`deploy.ps1` again.

## Courses and autopilot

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
  all of that can be changed. Move the camera yourself to take over.
  With "Look at sights" on, it often picks one of 31 landmarks nearby, such as the Statue of Happiness, instead. It cannot
  tell whether a building is in the way.
  If it does not look around, `Documents\Rockstar Games\GTA IV\GTRunIV\camera.log` shows why.
- **Wander** sends the autopilot to one random street corner after another, on the island you are on.

**World** in the menu sets the weather and the time of day. The weather stays until you choose another, or "The game's own".

**Islands that the story has not opened yet** give you a wanted level, and their bridges are blocked. "No wanted level" helps
only while the treadmill is moving you.

The autopilot does not watch for traffic. To add courses, put the files in
`Documents\Rockstar Games\GTA IV\GTRunIV\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s format.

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

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes,
   which can take a few minutes, saves the one that works and turns on "Allow incline control". Or enter the code yourself.
   Start with a low "never above". Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\Rockstar Games\GTA IV\GTRunIV\GTRunIVConfig.ini`.
  Close the game before editing it.
- The bridge's own settings are in `bridge\config.local.toml`, which the Bridge menu changes.

## Troubleshooting

- **No message when the game loads:** look in `ScriptHookDotNet.log` in the game folder.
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
5. The camera looks around without jerks, and gives control back.
6. Jumping to a place does not drop the character through the ground.
7. Typing the treadmill's address does not move the character.

## How it knows the roads

Scripts cannot ask GTA IV which roads lead where, so the mod reads them from the game's own `pc\data\cdimages\paths.img`, without
changing it. That is an unencrypted version 3 IMG archive of 64 `.nod` files. Each has a 16-byte header (nodes, road nodes,
other nodes, links), then 32 bytes for each node and 8 for each link. The nodes that are not roads are the crosswalks. `RoadFile.cs` has the
details, and the tests check every course against the installed game.

## Tests

```powershell
dotnet test tests\GTRunIV.Core.Tests
```

The tests of the road map need the game; set `GTAIV_DIR` if it is not in Steam's usual folder. To include the test that starts
and stops the real bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`.
