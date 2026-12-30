# WitcherRun: The Witcher 3

Walk or run on a treadmill to move Geralt in **The Witcher 3: Wild Hunt** (the remastered version, 5.0 and later).

The [bridge](../../bridge/README.md) reads the treadmill, and this mod moves Geralt at the matching pace: a walk up to 4.0 mph, a
run from 4.1 and a sprint from 8. Steer with the mouse, or let the autopilot follow a course, your waypoint on the map or the
road. Sessions are saved as FIT and TCX files. It is the Witcher version of [GTRunV](../gta5/README.md),
[GTRunIV](../gta4/README.md), [SkyRun](../skyrim/README.md) and [CyberRun](../cyberpunk/README.md).

> **Not tried in the game yet.** It builds, and everything but the last step into the game is tested: the mod walks through a
> simulated game, and finds its way over the real maps. The calls to the game itself, the camera and the drawing have not been
> run. **Save your game first**, and see [To check in the game](#to-check-in-the-game).

## Setup

Set up the [bridge](../../bridge/README.md) first. You also need:

1. [TW3SE](https://www.nexusmods.com/witcher3/mods/13837) 1.4.5 or later, a script extender. Install it as its page says. Its own menu
   is on F2.
2. To build the mod: Visual Studio with "Desktop development with C++", which has everything else.

Made for version 5.02 with DirectX 12 (`bin\x64_dx12`). The DirectX 11 version does not work.

```powershell
.\deploy.ps1       # builds the bridge and the mod, and installs the mod; close the game first. Game elsewhere? Add -GameDir
```

The first build downloads and compiles libraries, which takes a few minutes.

## Play

1. Close the iFit app, which can hold the treadmill's Bluetooth connection.
2. Load your game. The mod starts the [bridge](../../bridge/README.md) in the background.
3. Stand on a road and press **Home**. Wait until the screen no longer says it is connecting.
4. Start the belt from the treadmill console at a slow walk.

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

**People, beasts and monsters leave you alone** from when you press Home until you stop following, and **nothing can hurt you**. Your
stamina stays full while the belt moves you. All this can be turned off under Options. Turn it off to fight on your walk.

**Speeds:** walking matches the belt. Running and sprinting are faster in the game than on the belt, as in the other mods.
"Running speeds" under Options makes them match too. The speed, pace and distance on screen are always the treadmill's.

On a horse, in a boat, in the water, in talks and in scenes the mod does nothing. The belt runs on.

### How it moves you

The mod gives the game the stick of a controller, pushed a little for a walk and fully for a run, and runs Geralt's animations faster
or slower until he has the right speed. It presses no keys, so your key settings do not matter. The first seconds of each pace
may be a little off, while it learns how fast the animations are. A very slow belt means a very slow animation.

## The bridge

The mod starts the bridge with your game and when you press Home, and the bridge quits when the game closes, even after a
crash. If one is already running, the mod uses that. **Bridge** in the menu shows its state, starts and stops it, and has all
its settings, such as the treadmill's address and speed smoothing. They are saved in `bridge\config.local.toml`, and
the bridge restarts to apply them when you leave that menu.

To start it yourself instead, turn off "Start automatically" and use `bridge\start.ps1`. If you move this folder, run
`deploy.ps1` again.

## Courses and autopilot

- **Courses** in the menu takes you to the start and follows the way. The mod makes them itself, from the signposts and roads of the land
  you are in: up to 15, of about 2, 5 and 10 km. They are the same each time. You can resume an unfinished course.
- **Autopilot** (Delete) steers to the next point of the course, or to the waypoint you set on the map. With neither, it follows the
  road you are on. Without autopilot, you steer.
- **Autopilot walks on** in the menu: *Roads* keeps to roads and paths even if that is longer. *Direct* goes the shortest way, also
  through fields and woods.
- **Show the path:** dots on the ground show where the autopilot is going.
- **Places** in the menu takes you to any signpost or harbour of the land you are in, also those you have not found yet. **That can take you
  past parts of the story.** Use a saved game that you do not need, or go only where you have been.
- **Camera** in the menu: look around on autopilot. It is off until you turn it on. Every so often the camera turns to a side or up for a
  few seconds, and Geralt walks straight on. With "Look at sights" on, it often picks a signposted place nearby that is not hidden.
  Moving the mouse gives you the camera for a few seconds.
- **Wander** sends the autopilot to one random place after another.

The first time you follow the treadmill in a land, the mod reads its map, which can take up to about 15 seconds in Velen and Novigrad. Until
then the autopilot waits. It knows the ground and the roads, but not doors: it stays out of houses.

If it gets stuck, it looks for a way around, and after about 16 seconds hops a few metres ahead.

**World** in the menu sets the weather and the time of day. Changing the time can upset quests that wait for a certain hour.

To add courses of your own, put the files in `Documents\WitcherRun\Courses`. They are in [GTBikeV](https://github.com/gtbikev/courses)'s
format, with positions in the game's metres and one more field, `"World"`: `prolog_village` (White Orchard), `novigrad` (also Velen),
`skellige`, `kaer_morhen` or `bob` (Toussaint).

## Activities

Each session with a minute or more of movement is saved to `Documents\WitcherRun\Activities` when you stop following, and once a
minute until then. Distance and speed are the treadmill's. The route is the one you took in the game, placed on the Pacific Ocean.

Each session is saved as both FIT and TCX. Import only one of the two, or the app may count the session twice.
Calories are the treadmill's own estimate; if it reports none, they are 0 in the TCX file, which requires them.
The FIT file also has the total ascent at the treadmill's incline, if it reports that. The altitude is the game's.

The bridge does the recording, so a walk is also saved if the game crashes. If you restart the bridge during a walk, the
rest becomes a second activity, and the distance on screen starts again from 0. Loading a saved game ends the session.

**Files older than 30 days are deleted for good** when the bridge starts. To keep one, rename it or move it elsewhere.

## Incline control

**This moves the treadmill.** It is off until you turn it on in two places:

1. In the game's menu, under Bridge: with the belt stopped, choose "Find the activation code". It tries the known codes,
   which can take a few minutes, saves the one that works and turns on "Allow incline control". Or paste the code yourself.
   Start with a low "never above". Keep the code secret.
2. In the game's menu, under Incline. "Practice mode" shows the changes without sending them, and needs only this step.

Velen is mostly flat. Skellige and Kaer Morhen are steep.

Stand on the treadmill, wearing the safety key, the first time you try it. The incline changes by 0.5 to 2% at a time, at
most every 10 seconds, and only while the belt is moving. It goes back to `reset_pct` when you stop following, when
you quit the bridge with End or Ctrl+C, or 10 seconds after the game closes.

**If Bluetooth drops, or you close the bridge's window, the incline stays where it is.** Use the console.

## Settings

- The menu has every setting, including the keys. They are kept in `Documents\WitcherRun\WitcherRunConfig.ini`. Close the game
  before editing it.
- The bridge's own settings are in `bridge\config.local.toml`, which the Bridge menu changes.
- A game saved while you follow the treadmill notes that Geralt could not be hurt and was left alone, and the mod undoes both when that game is
  loaded. **Without the mod they might stay**, so stop following before you save if you mean to remove it.

## Troubleshooting

The mod's logs are in `Documents\WitcherRun`. TW3SE's is `bin\x64_dx12\tw3se\tw3se.log` in the game's folder.

- **Nothing at all on the screen:** see TW3SE's log. Its menu (F2) lists the mods that it has loaded.
- **After a game update:** TW3SE needs a new version first. The mod itself may go on working.
- **The mod says that it has stopped:** the reason is on the screen or in `errors.log`. Restart the game.
- **The autopilot gets stuck, or Geralt has the wrong speed:** `autopilot.log` records where it was going and the speeds, every
  second. The previous session's is `autopilot.old.log`.
- **The bridge does not start or stops:** the reason is on the screen and in `bridge.log`. If you started it yourself, check
  that `port` in its config matches the one in the Bridge menu.
- **`No signal from treadmill`:** see the [bridge](../../bridge/README.md).

## To check in the game

With "Simulated treadmill" on, and the real belt off, in a saved game you can lose:

1. The welcome message shows, and the menu opens and works with the number pad.
2. Geralt walks, runs and sprints at a steady speed, his steps look right, and he stops when the signal is lost. `autopilot.log` shows the
   wanted and the real speed.
3. Your normal controls and speed are back when the belt stops and when you stop following.
4. Without autopilot he goes where the camera looks, with the mouse and with a controller.
5. The autopilot turns the camera smoothly, and gives it to you when you move the mouse. It gets through a whole course.
6. The dots lie on the road, and stay in place when you turn the camera.
7. The names under Places are right, and jumping to a far one does not drop Geralt through the ground.
8. He stops in the map, the inventory, talks, scenes, TW3SE's menu and other windows, on Roach, in a boat and in water.
9. A waypoint on the map leads the autopilot there, in Velen, across the Pontar and into Novigrad.
10. Monsters and guards ignore you while following, and notice you again afterwards. A fall does no harm.
11. Save while following, load that game: the walk has stopped, and Geralt can be hurt and is noticed again.
12. Weather and time of day change, and the weather can be given back to the game.
13. With "Look around on autopilot" on, the camera glances aside and Geralt walks straight on.
14. The slope on screen makes sense in Skellige, and is about 0 on a bridge.
15. Going to another land (Skellige, Toussaint) while following: places, courses and roads are that land's.

## How it knows the roads

The mod reads the land from the game's bundles, without changing them: which ground can be walked on, how high it is, what it is painted with
(roads have their own paints), and the nets that people use on bridges and in towns. Doors are left out. `Core/Bundle.cpp`
and `Core/WalkMap.Load.cpp` have the formats. The signposts and their names come from the running game.

## How it is put together

- `WitcherRun.dll`, a TW3SE plugin, has all the logic. It gives Lua one function, `w3.plugin.WitcherRun_Tick`, which takes the state of
  the game and answers with what to do and show, as JSON (`Core/Frame.h`).
- `lua/`, the script, calls it in every frame. `game.lua` reads and changes the game, `way.lua` looks for a way around, and `draw.lua` draws.

## Tests

```powershell
.\build.ps1 -Test
```

The tests run the plugin's code and the real script against a small stand-in for the game (`tests/fakegame.lua`). Those of the real maps
need the game; set `WITCHER3_DIR` if it is not in Steam's usual folder. To include the test that starts and stops the real
bridge, set `GTRUN_TEST_BRIDGE` to the path of `treadmill-bridge.exe`. `-NoPlugin` leaves out the plugin itself, which makes the build faster.

## Libraries

[TW3SE](https://github.com/MaximdeWinter/TW3SE), whose headers the build downloads, is under the PolyForm Noncommercial licence: the built
plugin may not be used commercially. nlohmann/json and zlib have licences of their own, which allow everything. The tests also use Lua.
