# Plan: treadmill mods

## Several games

**Decided 2026-12-29:** one separate bridge for every game, and a small mod of its own for each, all in this repo. Mods share
the bridge and its [protocol](protocol/README.md), not a framework: movement, cameras, menus and pathfinding differ too
much. A separate bridge also works for games that cannot load C# (Skyrim, Cyberpunk 2077 and The Witcher 3), survives a game crash, and
keeps the incline limits in one place.

```
bridge/          C# (.NET 10): src/Treadmill.Bridge, src/IFit.Core, src/IFit.Cli, tests
protocol/        the messages, and samples that the tests of both sides read
mods/gta5/       GTRunV: src, tests, courses, spikes, deploy.ps1
mods/gta4/       GTRunIV: src, tests, courses, deploy.ps1
mods/skyrim/     SkyRun: src, tests, courses, build.ps1, deploy.ps1
mods/cyberpunk/  CyberRun: src (C++ and Lua), tests, courses, build.ps1, deploy.ps1
mods/witcher3/   WitcherRun: src (C++ and Lua), tests, build.ps1, deploy.ps1
mods/rdr2/       Red Dead Run 2: src, tests, courses, deploy.ps1
```

1. **Done:** move the GTA V mod to `mods/gta5`, unchanged.
2. **Done:** the bridge in C#, with the same messages and safety rules as the first bridge.
3. **Done 2026-12-29:** the first bridge is deleted, and with it the keyboard and controller modes.
4. **Done:** the mod starts, stops and restarts the bridge (`Core/BridgeHost.cs`), and its menu changes the bridge's config
   (`bridge/src/Shared/BridgeConfig.cs`, `ModMenu.Bridge.cs`). Works in the game.
5. **Written:** recording (FIT/TCX), distance and time, and the slope-to-incline logic are in the bridge (`GameSession.cs`), so
   that they are not written again in C++. Mods send position and slope. Not yet tried in the game. Pace thresholds are still
   in the mod: they are about GTA's animations.
6. **Written 2026-12-29:** GTRunIV, the GTA V mod for GTA IV: The Complete Edition, in `mods/gta4`. It came before Skyrim. The bridge
   and the protocol did not have to change. Tested in the game on 2026-12-30: see its [README](mods/gta4/README.md).
7. **Written 2026-12-29:** SkyRun, for Skyrim Special Edition (SKSE, C++), in `mods/skyrim`, with everything GTRunIV has except
   sidewalks, crosswalks and the options about police and falling over. The real test of this design: the bridge and the protocol did
   not have to change. Tested in the game on 2026-12-30: see its [README](mods/skyrim/README.md). Decided then: looking around stays
   third person only, and the mod says so on the screen in first person.
8. **Written 2026-12-29:** CyberRun, for Cyberpunk 2077 2.51 (RED4ext plugin in C++ and a Cyber Engine Tweaks script), in
   `mods/cyberpunk`, with everything SkyRun has. The bridge and the
   protocol did not have to change. The mod walks through a simulated game and the real map in its tests. Tested in the
   game on 2026-12-31, also with the real treadmill: see its [README](mods/cyberpunk/README.md). Decided on the way:
   - A plugin and a script, because Cyber Engine Tweaks has no sockets and cannot start programs. All logic is in the plugin.
   - Movement is real input (W, Shift and the mouse, with `SendInput`) with the speed set through the game's `MaxSpeed` stat.
   - Looking around turns V's camera component against the body, which walks on. That works in the game: with the view 44 degrees aside, V
     walked straight on. The mod still checks the direction V walks in, and stops glancing if it follows the camera.
   - Routes come from the lanes of the game's crowds and traffic, as the game's navigation mesh is only loaded near the player.
   - **Changed 2026-12-31, after the first runs in the game:**
     - The autopilot steps aside for people, cars and barriers (`Core/Sidestep.cpp`, `lua/near.lua`). People do not make way for V, so it looks
       3 s ahead for them. Traffic does not stop either, so by default it cannot throw V over.
     - A sprint lasts until W is let go: pressing Shift again does not end it. So the mod lets go of W for a moment to go back to a jog.
     - The view follows the way more slowly than V turns (`Core/SteadyView.cpp`), as it swung about in crowds.
     - The game can take no keys while Windows says that its window is active, as when a Windows setting was open. The autopilot took V for
       stuck, hopped ahead and learnt a wrong mouse sensitivity. Now it tries a small turn, and waits if that does nothing. That is only
       tested in the simulated game.
9. **Written 2026-12-29:** WitcherRun, for The Witcher 3 remastered 5.02 (a TW3SE plugin in C++ and its Lua script), in `mods/witcher3`, with
   everything CyberRun has. The bridge and the protocol did not have to change. The mod walks through a simulated game and the real
   maps in its tests. Tested in the game on 2026-12-30: see its [README](mods/witcher3/README.md). Decided on the way:
   - Movement is the controller's stick, answered by a hook on the game's own input function, with the speed set through the animation
     speed. No key presses, and the camera is turned through the game's camera functions.
   - Routes come from the game's cooked walkable ground and nets, with the roads recognised by the paint on the terrain.
     **Fixed 2026-12-30, after a run in Toussaint:** the nets also cover the woods around villages and castles, and counted as streets, so the
     autopilot cut through them. Roads now also come from the game's drawn map (`Core/DrawnRoads.cpp`), as some have no paint and some fields do.
     Of the ways between signposts in Toussaint, 6% are now over open ground instead of 16%. In the game it follows the roads better.
   - **Added 2026-12-30:** the autopilot steps aside for people, beasts, carts and fences (`Core/Sidestep.cpp`, `lua/near.lua`) instead of pushing against
     them. In the first run it stood still against someone for 5 s. The script looked five times a second, which seemed to slow the
     game, so now it looks once every 2 s, further ahead, and the plugin remembers where things were. That made the game stutter
     every 2 s, so now each look is spread over many frames and uses the game's own search for people. If a frame still takes over 20 ms,
     `autopilot.log` says for what ("looking around took"). Tested in the game: no more stutter.
     On steep stairs it took the way ahead for blocked and weaved, as it looked for the ground too near to its own height; now it follows
     the slope. That last fix is only tested in the simulated game.
   - Places are the game's own signposts, asked from the running game, and courses are made from them. So no courses are shipped, and
     every land has some.
   - **Added 2026-12-30:** a course builder outside the game (`src/CourseBuilder`): a program that reads the game's files and shows a map in the
     browser. It uses the mod's own path finder. The background is the game's own drawn map.
   - **Also 2026-12-30:** the same for Cyberpunk 2077, with what both share moved to `mods/shared/course-builder`. Its map is drawn from the models and
     data of the game's own 3D map.
   - **Also 2026-12-30:** the same for Skyrim, both GTAs and Red Dead Redemption 2. Skyrim's uses the C++ server, and draws the land from the heights in the game's plugins. The
     other three have a server in C# (`mods/shared/course-builder/dotnet`) for the same page, so that they can use their mods' own path finder. GTA IV's roads and buildings come
     from its files. GTA V's files are encrypted, and Red Dead's roads are only known in the game, so those mods save the road map from their menu.
     GTA V's saving works in the game (65,416 points), so that map now comes with the mod (`mods/gta5/map`), and one saved by the user goes first.
     Red Dead's saving works too, so its map comes with the mod in the same way. It is two saves merged (45,968 points): the first only followed
     roads from known places and missed those around Colter; the second swept the whole map in 47 s, but the game gave nothing for some blocks that it called loaded. The
     saving now waits 0.1 s for each square. That wait came after the tests in the game, so compare the next save with the map in `mods/rdr2/map`.
10. **Written 2026-12-29:** Red Dead Run 2, for Red Dead Redemption 2's story mode (Script Hook RDR2 and ScriptHookRDR2DotNet-V2, C#), in `mods/rdr2`,
   with everything GTRunIV has except sidewalks and crosswalks. The bridge and the protocol did not have to change. Tested in the
   game on 2026-12-31 and 2027-01-01: see its [README](mods/rdr2/README.md). Decided on the way:
   - The game gives scripts the points of its roads without their links, so the mod infers those (`Core/RoadGraph.cs`).
   - The game ignores the animation rate for the player: in the first test, on 2026-12-31, the character walked at 3.1 mph at any rate. So the pace is
     set with the move blend ratio (1 walk, 2 run, 3 sprint, and between), from a curve that "Measure the speeds" makes. Measured the same day: 1.7 mph at 0.25, 3.1 at 1, 4.1 at 1.25, 7.9 at 1.75, 11.8 at 2, 15.2 at 3.
     The user decided to walk up to the game's own full walk, 3.1 mph, taken from that curve, and to sprint from 8.0 as in the other mods.
   - The first routes were a median of 2.4 m and at most 8.9 m from the middle of the road, because the autopilot kept left and aimed 25 m ahead. Now it keeps
     near the middle and aims 8 to 16 m ahead. `autopilot.log` also records what the ground is made of across the road, in case the road points
     themselves are not good enough. In the game that gave a median of 0.7 m and at most 3.3 m, and the ground
     under the road's middle was of other materials than beside it, so the points are good. Looking around in first person works too.
   - The game writes a position as three numbers of 8 bytes, but the hook's Vector3 has 4 for each. Use `GameVector` wherever the game fills one in.
   - Positions of places and courses are those of buildings, from a public list. The mod goes on to the nearest road.

11. **Written 2027-01-01:** releases for people without the source (`release/`): a zip per mod with `Install.cmd`, on GitHub and Nexus Mods, all starting at 1.0.0.
   Decided on the way:
   - Each mod has its own version and tag, and they share one installed bridge, which is never replaced by an older one.
   - The bridge and the C# course builders carry .NET with them, so the zips are large but need no runtime. The C++ ones need Microsoft's Visual C++ runtime.
   - Built on the user's PC, not by GitHub: the C# mods compile against script hooks that come with the installed games.
   - The bridge can look for treadmills (`--scan`), so the `ifit` tool, which can set the belt's speed, is not shipped.

**Linux:** Windows first. Bluetooth is behind `IBleConnection`, so a BlueZ version can be added. Before claiming support,
someone with a Linux PC must read a treadmill for five minutes, and each game's mod loader must be checked under Proton.

---

# GTA V (GTRunV)

The rest of this file is the plan and design of the GTA V mod. Paths are relative to `mods/gta5` unless they start with
`bridge`.

## Context

Grand Theft Bike V (GTBikeV) turns a smart bike trainer into a GTA V controller. The goal is a
**standalone, open-source mod for treadmill walking and running**: the player character moves on foot,
without a bike, at the speed of the treadmill belt. It must **reuse GTBikeV's course format and route
builder**, so the existing courses and the tools for authoring new ones keep working.

**The hardware we actually have is an iFit treadmill, which speaks a proprietary BLE protocol, not
standard FTMS/RSC/ANT+.** That protocol (and the device activation it needs) was reverse engineered by
[ianchi/ifit](https://github.com/ianchi/ifit), which `bridge/src/IFit.Core` ports to C#. A **local data bridge** built on
it decodes the treadmill and streams plain telemetry to the game side over a localhost socket. This has two big payoffs:

1. **The hardest part is already done and proven on the real treadmill** (we have read live speed,
   incline, mode, and have set incline, with a known-good activation code saved for this device).
2. **It avoids the BLE radio problem** that killed the GTBikeV/FTMS-relay route (a single Bluetooth
   adapter can't connect to its own advertisement, so the relay needed a second machine). With the
   bridge, telemetry travels over `127.0.0.1`, not over the air, so everything runs on one PC.

**Decision: build MVP-first, in three shippable phases, risk-ordered.** Each phase stands on its own and
is independently testable. We only start the next phase once the previous one is validated.

**Target: GTA V Enhanced, Story Mode only.** See **Target platform** below. Legacy is not a target.

What the reference folder shows (`reference-gtbv\`, a **sibling** folder, never
committed to this repo; the duplicate under `reference/` in this repo must stay git-ignored or be deleted):
- **The GTBikeV DLLs are closed source and have no licence.** Treat them only as a design reference: do
  not decompile, copy or redistribute them. Their metadata shows that GTBikeV 0.8 already has a basic
  running mode, which the user will try separately. It has `SportType.SPORT_TYPE_RUNNING`, a
  `RunningSpeed` device function, BLE `FTMService.OnFTMSTreadmillDataReceived`, `RSCService`, ANT+
  FootPod, and `changeRunningAnimation` / `changeClothingToRunningKit`. It uses the clipsets
  `move_m@jog@`, `move_f@runner`, `move_m@generic` and `walk` / `run` / `sprint`. That confirms the
  locomotion approach below (clipset plus gait).
- **Courses** (`courses-master/`, licence CC0): JSON files with `Name`, `StartPoint{X,Y,Z}`,
  `Props[{Name,Position,Rotation}]`, `WayPointList[{X,Y,Z,Routed?:"False",CloseByRange?:n}]` and an
  optional `WayPointConfig{Color,Radius}`. The library index `api/courses.json` has
  `CourseList[{Id,Name,Author,Description,Version,Type:["bike","run"],Category}]` and a
  `DestinationList`. **`Type` already marks courses suitable for running.**
- **Route builder** (`route-builder-master/`, MIT, VB.NET): converts Map Editor XML into this same
  JSON. It works unchanged for the new mod, so no fork is needed.

Design decisions made with the user: support our treadmill through the iFit bridge, plus a
simulated source (native BLE FTMS / RSC foot pod / ANT+ stay in the design but are deferred); provide
**both** autopilot and manual steering; make **incline control opt-in with limits**; and **never control
belt speed or start/stop the belt** (safety — confirmed on the real device: `Kph=0` is rejected below
the 0.8 km/h minimum, and starting the belt is a real physical action).

## Target platform: GTA V Enhanced

- **Script loader:** ScriptHookV (a build that supports the installed Enhanced version) plus the community
  fork **ScriptHookVDotNet Enhanced (SHVDNE)**, https://github.com/Chiheb-Bacha/scripthookvdotnetenhanced.
  The original SHVDN targets Legacy. SHVDNE says it runs v3 scripts built for Legacy unchanged, as long as
  they do not use their own memory patterns, so **this mod uses natives and the v3 API only, never memory
  patterns**.
- **Current state of this PC (2026-12-26):** Enhanced 1.0.1158.16 with ScriptHookV 3889.0/1158.13. It is not
  officially listed for .16, but it loads: the log says `Success, game version is VER_EN_1_0_1158_13` and
  NativeTrainer registers. SHVDNE v1.1.0.6 (also made for .13) is installed and
  loads scripts. Its console key is F3, because NativeTrainer uses F4. Mods go in `scripts\`.
- **Version matching:** a game update can break ScriptHookV and SHVDNE until both are updated. Record the
  working trio (game, ScriptHookV, SHVDNE) in the README and hold back Steam updates while developing.
- **BattlEye off:** launch with `-nobattleye`. Never use the bridge or the mod in GTA Online.
- **Paths:** Enhanced uses `Documents\Rockstar Games\GTAV Enhanced\`, not `GTA V\`. The code gets this folder
  from one place; it is not hard-coded elsewhere.
- **Still to verify in the game:** LemonUI under SHVDNE.

## Phased roadmap (overview)

| Phase | Name | What it is | Game modding? | Rough size | Proves |
| :---- | :--- | :--------- | :------------ | :--------- | :----- |
| **1** | **MVP** | A bridge reads the treadmill and drives a **virtual Xbox controller** (graded stick; keystrokes as fallback). | None | Hours | Is treadmill-driven walking in GTA actually fun? Is the speed→gait feel right? |
| **2** | **Core mod** | A real **SHVDNE** mod drives the player ped with **proportional** speed from live telemetry over a localhost socket; manual steering, HUD, config. | Yes (SHVDNE) | Weeks | Smooth, proportional on-foot locomotion and a usable product. |
| **3** | **Full GTBikeV-grade** | Autopilot, GTBikeV courses, FIT activity recording, opt-in incline control, polish. ANT+ / native BLE deferred. | Yes | Weeks+ | Feature parity with GTBikeV, for running. |

The MVP exists to de-risk the single biggest unknown cheaply — whether the experience is worth building
a full mod for — before writing any C#. Phases 2 and 3 are the full mod; their detailed design is in
**Core design** below, and their steps are in **Phase 2** and **Phase 3**.

## The iFit bridge (shared by all phases)

A small C# program (`bridge`) that turns the treadmill into a simple, game-agnostic telemetry source: it serves
line-delimited JSON on `127.0.0.1` for the mod to read.

How it reads the treadmill:
- **It polls; there is no push stream.** `IFitBleClient.StartWatch` is a loop that sends the same read
  request as `get` (every 5 s by default), and BLE notifications only carry the replies. The bridge runs its
  own loop, reading `Kph`, `Distance`, `CurrentIncline`, `Pulse` and `Mode` on one
  long-lived connection, because `StartWatch` does not read distance and hides failures.
- **Measured on our treadmill (2026-12-26, 5 min, during a Steam download):** 2.37 Hz, longest gap 0.49 s, no
  failed reads. The client's fixed sleeps (0.4 s per read) set the rate. Not yet seen: warmup
  (`Mode` 10), the safety key (`Mode` 8), and jogging speeds.
- **Speed is `Kph` while `Mode` is running (2 = active, 10 = warmup), otherwise 0.** `CurrentKph` read 0 in all
  711 samples, so it is not used. `Kph` is the *target* speed, but it follows the console and drops to 0 on
  pause, and integrating it matched the device's distance within 1 m on each segment (1.6 and 3.21 km/h).
  Limitation: it changes at once, while the belt takes time to catch up; the average hides part of that.
  The device may compute distance from the target too, so this does not prove the physical belt speed.
- **Distance is `Distance`, in metres.** `CurrentDistance` drops to 0 during a pause, so it is not used.
- **Calories are `Calories`** (checked on our treadmill, 2026-12-30): it matches the display, keeps its value during a pause and
  goes back to 0 at a full stop (`Mode` 1). `CurrentCalories` drops to 0 whenever the belt is not moving, so it is not used.
  They go into the FIT and TCX files only, not to the games.
- **The climb is `Unknown76`**, in tenths of a millimetre (measured on our treadmill, 2026-12-30: 200 per metre at 2%). It matches the
  display's vertical feet (19400 = 6.4 ft, shown as 6), follows the incline that was set, and keeps its value during a pause.
  `Unknown75` read the same. Not yet seen: a full stop, and other inclines. It goes into the FIT file only, as total ascent; TCX has no field for it.
- `speed_mps` is an exponential moving average over ~1 s.
- **Belt-stopped detector:** idle as soon as a sample has `Kph` = 0 or a `Mode` that is not running (3 = pause,
  1 = idle, 8 = safety key missing). Going idle resets the average. No low-speed threshold is needed, so the
  slowest belt speed (0.8 km/h) still counts as walking.
- **Stale watchdog, independent of the poll loop:** if there is no good sample for 2 s (disconnect, read
  error or a hung request), release all input or publish `"stale":true`, then reconnect. Each read has a
  timeout; the client's 10 s default is too long.
- **Read-only by default:** connect **without** the activation code. Reads do not need it, and it unlocks
  control of the belt. Only the Phase 3 incline option loads it.
- Reconnect hygiene learned on Windows: leave a few seconds between connect attempts; a clean disconnect
  on exit avoids a stale GATT handle that stalls the next connect (roughly 20–30 s).

Socket protocol, telemetry bridge→game, one JSON object per line:
```json
{"t":1735249200123,"speed_mps":1.61,"distance_m":42.0,"incline_pct":2.0,"source":"ifit","belt_moving":true,"stale":false,"can_incline":false}
```
The bridge keeps sending lines while the treadmill is unreachable, with `"stale":true` and zero speed, since
the socket can stay open after Bluetooth is lost.

Game→bridge: where the character is, the slope, and what the player wants. See [protocol](protocol/README.md).
A client that sends anything else is disconnected, so a web page that posts to the port cannot slip a command in.

**The only thing a game can cause on the treadmill is an incline within a configured range. There is no speed or
start/stop command** — the safety rule is enforced in the bridge, not just the game. It calls
`SetInclineAsync` on the **connection it already holds**; running `ifit set` would open a second BLE
connection. The raw client can also set speed and start the belt, so it stays private to a wrapper that
exposes only reads and the incline, with a test that no other characteristic is ever written.

## Tech stack

- **Phases 2–3 (mod):** C#, **.NET Framework 4.8**, the **ScriptHookVDotNet v3 API** run by **SHVDNE**.
  **LemonUI.SHVDN3** for menus. JSON uses .NET's own `DataContractJsonSerializer`, and FIT files our own small encoder,
  so LemonUI is the only extra DLL. The tests check FIT files with `Garmin.FIT.Sdk`.
- **Deferred**, for **standard** hardware (not our iFit): BLE through the WinRT APIs (`Windows.Devices.Bluetooth`) via
  NuGet `Microsoft.Windows.SDK.Contracts`, in-process; GTBikeV's `BLE_Receiver` proves this works. ANT+
  through the ANT Windows SDK managed wrapper (`ANT_NET.dll` / `ANT_WrappedLib.dll`).
- Logic that does not need the game lives in `src/GTRunV/Core/` with **no SHVDN dependency**, so it is tested outside it.

## Core design

### 1. Sensor layer
Built: `BridgeClient` and `Telemetry` in `Core/`, for the iFit bridge only. The rest of this section is the design for
other hardware, deferred until someone can test it.

- `ISensorSource` raises samples into a `SensorHub` that holds the latest
  `RunnerData { SpeedMps, TotalDistanceM?, CadenceSpm?, HeartRate?, TreadmillInclinePct?, Timestamp, Source }`.
  Access is thread-safe through a lock or a swapped immutable record. **BLE, ANT and socket callbacks
  never call game natives**; the game tick reads the snapshot.
- **iFit bridge** (primary for our hardware): a TCP client to the bridge;
  parses the JSON lines above into `RunnerData`. If the socket drops, a line says `"stale":true`, or no line
  arrives for 2 s, it marks the source stale and the game falls back to idle (belt stopped) until it reconnects.
- Each data field gets a priority per source, as GTBikeV does with its
  `Power/Cadence/HeartRate/RunningSpeed` "Auto" device config. Speed priority: iFit bridge, then FTMS,
  then RSC, then ANT FE-C, then ANT SDM, then simulated.
- **FTMS** (service 0x1826): Treadmill Data 0x2ACD, notify. Parse the flags field and its optional
  fields: speed (uint16, 0.01 km/h), total distance (uint24, m), inclination (sint16, 0.1 %), HR and so
  on. For control, use the Feature characteristic 0x2ACC, Supported Inclination Range 0x2AD5, Control
  Point 0x2AD9 (indicate), with `RequestControl` (0x00) then `SetTargetInclination` (0x03, sint16
  0.1 %). **The code never sends opcode 0x02 (set target speed), 0x07 (start) or 0x08 (stop).**
- **RSC** (0x1814): Measurement 0x2A53. Speed uint16 in units of 1/256 m/s, cadence uint8, optional
  stride length and total distance.
- **BLE HR** (0x180D / 0x2A37).
- **ANT+**: SDM (device type 124), FE-C treadmill (type 17; General FE page 0x10 for speed, treadmill
  page 0x13), HRM (type 120). Read only; FE-C treadmills have no incline control.
- **Simulated**: the bridge's `--sim`.
- Speed smoothing and the "belt stopped" detector follow the rules in **The iFit bridge**.
  (The bridge already does this for iFit; native sources do it here.)

### 2. Locomotion: speed to on-foot movement (`Pace.cs`, `Mover.cs`)
- **Gait selection with hysteresis** from the smoothed speed: idle, walk, or run (thresholds
  configurable), and sprint. **Walk up to 4.0 mph, jog from 4.1 mph, sprint from 8 mph** (the user's
  definition). The hysteresis must be under 0.1 mph, the console's step, so both speeds get the right gait.
- **Clipsets** (running styles) are not used: the default ones look natural.
- **Speed control (measured on Enhanced 2026-12-26, `spikes/Locomotion/results-2026-12-26.csv`).** The blend
  ratio is not continuous: `TASK_GO_STRAIGHT_TO_COORD` gives three fixed gaits, walk (1.0) 1.741 m/s = 3.89 mph,
  run (2.0) 4.742 m/s = 10.61 mph, sprint (3.0) 7.055 m/s = 15.78 mph. `SET_PED_MOVE_RATE_OVERRIDE` scales
  each one linearly (tested 0.3 to 1.5, within 1 %), so `rate = target speed / gait speed` with **no closed
  loop and no calibration command**.
- **Lively speeds (the user's choice).** Walking matches the belt. A 4.1 to 7.9 mph jog plays at 7.4 to 9.5 mph in
  the game, and an 8 to 12 mph sprint at 12.7 to 15.8, because true speeds need the animations at 39 to 74 %, which
  looks like slow motion. HUD and recorded figures always come from the treadmill.
- **Which distance is "truth"**: the activity's distance and pace come from the treadmill, using the
  device's total distance when it reports one and integrated belt speed otherwise. Movement in the game
  is a best-effort visual match.
- **Player safety in the game**: refill stamina every tick (`RESTORE_PLAYER_STAMINA`), keep the wanted
  level at 0, optionally make everyone ignore the player, optionally disable ragdoll so cars do not knock
  you over, and disable the on-foot movement, sprint and jump controls while the mod is active (camera
  look stays enabled).

### 3. Steering (`Navigator.cs`)
- **Manual**: `TASK_GO_STRAIGHT_TO_COORD` toward a point 60 m along the camera's direction, sent again only when the
  direction changes by 3 degrees, the point gets close or the game drops the task.
- **Autopilot** (`RoadGuide.cs`, `Core/Roads.cs`): our own A* search over the game's road nodes, all loaded with
  `LOAD_ALL_PATH_NODES`. `TASK_FOLLOW_NAV_MESH_TO_COORD` walks to a point 25 m ahead, at the road's edge or on its
  sidewalk (`WalkOn` setting). The navmesh is only loaded near the player, so long navmesh paths are avoided. Without a
  destination it follows the road, straight on at junctions. Without a road it heads straight there and says so. A
  checkpoint with `Routed:"False"` gets a straight line. The first version used `GET_POS_ALONG_GPS_TYPE_ROUTE`; a
  recorded run (2026-12-27) went straight to the checkpoint instead of along the road.
  After about 12 s without progress, the character hops a few metres ahead.
- **Sidewalks** (`Core/Sidewalks.cs`): spots are planned 60 m ahead. Where the way would cross a street, a shortest-path
  search goes through the crosswalks, which are road nodes of kind 10 and 18. SHVDN does not list those, so `RoadGuide`
  reads the kind from the node's memory through SHVDN's `PathNode.MemoryAddress` (offsets as in SHVDN 3.9.0.6). It reads
  the highway flag the same way, because SHVDN reports every road as a highway. A spot that gets no nearer for 6 s is
  skipped, since some crosswalk ends cannot be reached. The recorded walk of 2026-12-28 stopped at several of them.
- From the log of 2026-12-29: `KeepToPavements` is not used, since a character not yet on a pavement turns round to the
  nearest one. Long walking tasks are given again every 14 m, because some went in circles after 20 m. The plan never
  returns to an earlier spot, and does not turn round to change sides of the street.
- **Path on the minimap** (`PathMap.cs`): the game's custom GPS route, simplified to 60 points (its real limit is unknown).
- **Sights** (`Core/Sights.cs`): a fixed list, as the game does not mark its landmarks. A ray checks that nothing is in the
  way, but only finds what the game has loaded nearby.
- **First-person camera** (`LookCamera`): also a scripted camera aimed by the compass, at the character's eyes. Turning the
  game's own camera instead missed by about 10 degrees in turns (log of 2026-12-29), even though `TurnLag` allows for how
  far the character turns before the picture is drawn. That is now only for when the scripted camera does not show.
  Not yet tried in the game.
- **Look around** (`Core/LookAround.cs`, `LookCamera.cs`, optional): a scripted camera aimed by the compass, because the
  game's own can only be aimed relative to the character and jerks when it turns. Only while the autopilot steers.
- Targets, in order: the course's next checkpoint, the wander destination, the map waypoint. Delete switches it on or off.

### 4. Courses (`Core/Course.cs`, `Navigator.cs`)
- Reads GTBikeV's JSON and the `courses.json` index. The menu lists those with `Type` containing `"run"`, or all.
- Folders: the mod's own `ModSettings\GTRunV\Courses`, `ModSettings` under **both `GTAV Enhanced` and `GTA V`** (where
  GTBikeV and the route builder put theirs), and any in the settings.
- Starting one teleports to the start, places the props, and shows the next checkpoint and its route. A checkpoint
  counts within `CloseByRange` (default 20 m, at least 5 m), only while following the treadmill on foot.
  `WayPointConfig` (used by 2 of the 40 files) is ignored.
- Most `run` courses are 3.6 to 7.7 km in a straight line between waypoints, so progress is saved and can be resumed.

### 5. Incline control (`Slope.cs`; in the bridge `InclineFollower.cs`), opt-in
- The slope is measured from ground height 10 m and 20 m ahead, and smoothed over about 2 s.
- Target = slope × scale (default 1), within the mod's limits (default 0 to 6 %), the bridge's (default 0 to 10 %) and
  the treadmill's own. Each change is 0.5 to 2 %, at most every 3 s, and only while the belt moves. It works from the
  incline the treadmill reports, so a lost request is made again, after 10 s. It was 5 s and 10 s
  until 2027-01-02, when the user found the treadmill 5 to 10 s behind the game.
- Off by default on both sides. Practice mode shows the changes without sending any.
- The bridge puts the incline back to `reset_pct` when following stops, incline control is turned off, the bridge quits
  (End or Ctrl+C), or 10 s after the game that asked disconnects. It never touches an incline it did not change. If
  Bluetooth is lost it cannot, and says so when it quits.
- For standard FTMS (deferred), the Control Point would be used under the same limits.

### 6. HUD, menus and config
- HUD: speed, pace, distance, moving time, gait or what is wrong, slope, incline and where the autopilot is going.
- LemonUI menu (F9 by default).
- Config file `Documents\Rockstar Games\GTAV Enhanced\ModSettings\GTRunVConfig.ini`, with a small reader of our own that
  reports bad values. `ModSettings.cs` lists the settings.

### 7. Activity recording (in the bridge: `Activity.cs`)
- FIT, `sport=running`, `sub_sport=virtual_activity`, one record a second: the treadmill's distance and speed, the game's
  altitude and slope, and lat/long mapped from game X/Y as GTBikeV does. A lap ends with each finished course, and the
  timer stops with the belt. No heart rate or cadence. Files go in `GTAV Enhanced\GTRunV\Activities\`.
- TCX (Training Center v2) from the same recording, saved alongside the FIT file.

---

## Phase 1 — MVP: treadmill → virtual controller (no game modding)

**Finished, and since removed.** The first bridge turned the treadmill's speed into simulated keyboard or controller input,
to find out whether walking in the game is fun before writing a mod. Keyboard input worked in the game with the treadmill;
the controller was never tried.

**Still open:** compare with GTBikeV 0.8's running mode, if it runs on Enhanced. `ifit relay` on a second computer could
feed it, but that relay is untested with real equipment, so time-box this to an evening.

---

## Phase 2 — Core mod: proportional on-foot locomotion (SHVDNE)

**Goal:** a real mod that drives the player ped at a **proportional** speed from live telemetry over the
bridge socket, with manual steering, a HUD, a menu and config. This is the usable product. Maps to Core
design sections 1–3 and 6.

**Steps**
1. **Locomotion spike. Done** (`spikes/Locomotion`): three fixed gaits scaled by the rate override. The user chose
   **lively** speeds.
2. **Bridge socket mode and client. Done.** One mod DLL with a game-free `Core/` folder, instead of separate Core and
   Sensors projects. `--sim` on the bridge replaces `SimulatedSource`, and the bridge's status line `SensorTool`.
3. **Mod: manual steering, HUD, menu, config, player safety. Written**, not yet confirmed in the game.

**Validation**
- **Automated:** xUnit, for the bridge and the mod logic: gait thresholds, lively rates, telemetry lines, lost and silent
  connections, reconnecting, settings, units. With `GTRUN_TEST_PORT` set, one test reads a real bridge.
- **In the game with `--sim`:** walk, jog, sprint and back without flicker; steering follows the camera; the menu
  opens; Home and End work; the avatar stops when the simulated signal is lost.
- **In the game with the treadmill:** the gait tracks the belt, stopping it idles the avatar within about 2 s, and so
  does closing the bridge.

---

## Phase 3 — Full GTBikeV-grade: autopilot, courses, FIT, incline

**Goal:** feature parity with GTBikeV, for running. Maps to Core design sections 3 (autopilot), 4, 5 and 7.

**Built**
1. **Autopilot** (`Navigator.cs`, `Mover.cs`): map waypoint, random destinations and course checkpoints; follows
   roads or sidewalks, with straight lines for off-road checkpoints, and a hop when stuck.
2. **Courses** (`Core/Course.cs`): the 40 GTBikeV courses (CC0, in `courses/`), filtered to those marked for running;
   teleport to the start, props, checkpoints, route on the map, resume.
3. **FIT recording** (`Activity.cs`, now in the bridge): our own small encoder, checked with Garmin's decoder; one record a second,
   paused with the belt, a lap for each course finished, saved every minute.
4. **Incline control** (`Slope.cs`; `InclineFollower` and `InclineTreadmill` in the bridge): off by default on
   both sides, with practice mode, limits and resets.

**Not built (optional polish):** running outfits, sidewalk offset, bots, localisation.

**Deferred until someone has the hardware to test it:** `FtmsTreadmillSource`, `RscFootPodSource`,
`BleHeartRateSource`, `AntSdmSource`, `AntFecTreadmillSource`, `AntHrmSource`, FTMS incline control, and their
priority ordering (Core design section 1).

**Validation**
- **Automated:** all 40 courses load; progress and resume; the incline limiter; FIT files decode with Garmin's SDK; the
  bridge writes nothing but a clamped `Incline`, refuses other commands, and resets it.
- **In the game with `--sim`:** autopilot to a waypoint; the Alamo Sea course; wandering; practice mode; a saved FIT
  file opens in another program. Autopilot on roads and on sidewalks, with and without a destination.
- **On the treadmill:** compare the console's distance with the FIT file over 10 minutes; then incline control, **only
  with someone at the treadmill**, starting with a low limit.

---

## Cross-cutting notes

- **Safety is enforced in two places:** the bridge connects read-only until incline is enabled, then
  writes nothing but a clamped incline, and only its
  `InclineFollower` requests one, if the player also turned it on in the mod. Belt speed and start/stop are
  never sent from software.
- **Secrets:** the treadmill's activation code lives only in a git-ignored local config, never committed.
- **Keep this file current:** update the phase checklists and the roadmap table as milestones finish.
- **Status (2027-01-01):** all six mods have been tested in their games, and incline control has been validated with a real
  treadmill. It stays off until the player turns it on.
- **Prototype (2027-01-01):** `prototypes/real-places` follows real streets in Google's 3D tiles, in the browser. It works with the
  simulated bridge, but the user wants a 2 m camera, for which those tiles are too coarse. In progress: a city generated from
  open data, where one block of Broadway waits for the user to judge it. The plan and its status are in `prototypes/real-city/CITY_PLAN.md`.
