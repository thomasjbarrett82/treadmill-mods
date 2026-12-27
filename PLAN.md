# Plan: GTA V treadmill mod (working name "GTRunV")

## Context

Grand Theft Bike V (GTBikeV) turns a smart bike trainer into a GTA V controller. The goal is a
**standalone, open-source mod for treadmill walking and running**: the player character moves on foot,
without a bike, at the speed of the treadmill belt. It must **reuse GTBikeV's course format and route
builder**, so the existing courses and the tools for authoring new ones keep working.

**The hardware we actually have is an iFit treadmill, which speaks a proprietary BLE protocol, not
standard FTMS/RSC/ANT+.** That protocol (and the device activation it needs) is already reverse
engineered and working in the sibling Python project at `ifit-main` (the `ifit`
CLI: `scan`, `info`, `get`, `monitor`, `set`, `relay`, `activate`). Rather than re-implement iFit in C#,
we **reuse that project as a local data bridge**: it decodes the treadmill and streams plain telemetry to
the game side over a localhost socket. This has two big payoffs:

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
- **Current state of this PC (2026-12-26):** Enhanced 1.0.1158.16 is installed. ScriptHookV is 3889.0/1158.13,
  so it may reject this newer build; check `ScriptHookV.log` after the first launch. Phase 1 does not need it.
- **Version matching:** a game update can break ScriptHookV and SHVDNE until both are updated. Record the
  working trio (game, ScriptHookV, SHVDNE) in the README and hold back Steam updates while developing.
- **BattlEye off:** launch with `-nobattleye`. Never use the bridge or the mod in GTA Online.
- **Paths:** Enhanced uses `Documents\Rockstar Games\GTAV Enhanced\`, not `GTA V\`. The code gets this folder
  from one place; it is not hard-coded elsewhere.
- **To verify early in Phase 2:** LemonUI under SHVDNE. GTBikeV on Enhanced is also unconfirmed.

## Phased roadmap (overview)

| Phase | Name | What it is | Game modding? | Rough size | Proves |
| :---- | :--- | :--------- | :------------ | :--------- | :----- |
| **1** | **MVP** | Python bridge reads the treadmill and drives a **virtual Xbox controller** (graded stick; keystrokes as fallback). | None | Hours | Is treadmill-driven walking in GTA actually fun? Is the speed→gait feel right? |
| **2** | **Core mod** | A real **SHVDNE** mod drives the player ped with **proportional** speed from live telemetry over a localhost socket; manual steering, HUD, config. | Yes (SHVDNE) | Weeks | Smooth, proportional on-foot locomotion and a usable product. |
| **3** | **Full GTBikeV-grade** | Autopilot, GTBikeV courses, FIT activity recording, opt-in incline control, polish. ANT+ / native BLE deferred. | Yes | Weeks+ | Feature parity with GTBikeV, for running. |

The MVP exists to de-risk the single biggest unknown cheaply — whether the experience is worth building
a full mod for — before writing any C#. Phases 2 and 3 are the full mod; their detailed design is in
**Core design** below, and their steps are in **Phase 2** and **Phase 3**.

## The iFit bridge (shared by all phases)

A small Python program in this repo that depends on the `ifit` package and turns the treadmill into a
simple, game-agnostic telemetry source. One program, three modes:

- `--mode pad` (Phase 1, default): map speed to the left stick of a virtual Xbox controller.
- `--mode keys` (Phase 1 fallback): map speed to keystrokes, if the virtual controller driver is a problem.
- `--mode socket` (Phase 2+): serve line-delimited JSON telemetry on `127.0.0.1` for the mod to read.

How it reads the treadmill:
- **It polls; there is no push stream.** `IFitBleClient.start_watch` is a loop that sends the same read
  request as `get` (every 5 s by default), and BLE notifications only carry the replies. The bridge runs its
  own loop over `read_characteristics(["Kph", "Distance", "CurrentIncline", "Pulse", "Mode"])` on one
  long-lived connection, because `start_watch` does not read distance and hides failures.
- **Measured on our treadmill (2026-12-26, 5 min, during a Steam download):** 2.37 Hz, longest gap 0.49 s, no
  failed reads. The client's fixed sleeps (0.4 s per read) set the rate.
- **Speed is `Kph` while `Mode` is running (2 = active, 10 = warmup), otherwise 0.** `CurrentKph` read 0 in all
  711 samples, so it is not used. `Kph` is the *target* speed, but it follows the console and drops to 0 on
  pause, and integrating it matched the device's distance within 1 m on each segment (1.6 and 3.21 km/h).
  Limitation: it changes at once, while the belt takes time to catch up; the average hides part of that.
  The device may compute distance from the target too, so this does not prove the physical belt speed.
- **Distance is `Distance`, in metres.** `CurrentDistance` drops to 0 during a pause, so it is not used.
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

Socket protocol (mode `socket`), telemetry bridge→game, one JSON object per line:
```json
{"t":1735249200123,"speed_mps":1.61,"distance_m":42.0,"incline_pct":2.0,"cadence_spm":null,"hr":null,"source":"ifit","belt_moving":true,"stale":false}
```
The bridge keeps sending lines while the treadmill is unreachable, with `"stale":true` and zero speed, since
the socket can stay open after Bluetooth is lost.

Optional control game→bridge (Phase 3 incline only), one JSON object per line:
```json
{"cmd":"set_incline","pct":2.0}
```
**The bridge only ever accepts `set_incline`, clamps it to a configured range, and refuses any speed or
start/stop command** — the safety rule is enforced in the bridge, not just the game. It calls
`client.set_incline(pct)` on the **connection it already holds**; running `ifit set` would open a second BLE
connection. The raw client can also set speed and start the belt, so it stays private to a wrapper that
exposes only reads and `set_incline`, with a test that no other characteristic is ever written.

## Tech stack

- **Phase 1 (MVP):** Python 3.11 (`ifit` requires `>=3.11,<3.12`), the `ifit` package, and **`vgamepad`** (a
  virtual Xbox controller; needs the ViGEmBus driver). Fallback: **`pydirectinput`** for scancode keys.
- **Phases 2–3 (mod):** C#, **.NET Framework 4.8**, the **ScriptHookVDotNet v3 API** run by **SHVDNE**.
  **LemonUI.SHVDN3** for menus. **Newtonsoft.Json** for course files and the bridge protocol. The
  **Garmin FIT SDK** (NuGet `Garmin.FIT.Sdk`) for activity files.
- **Deferred**, for **standard** hardware (not our iFit): BLE through the WinRT APIs (`Windows.Devices.Bluetooth`) via
  NuGet `Microsoft.Windows.SDK.Contracts`, in-process; GTBikeV's `BLE_Receiver` proves this works. ANT+
  through the ANT Windows SDK managed wrapper (`ANT_NET.dll` / `ANT_WrappedLib.dll`).
- Sensor code lives in its own library with **no SHVDN dependency**, so it can be tested outside the game
  with a console tool.

## Solution layout (new, at the repo root `gtav-treadmill/`)

```
gtav-treadmill/
  PLAN.md
  README.md
  bridge/                       Python: the iFit bridge (all phases)
    gtrun_bridge/               `python -m gtrun_bridge`: core (logic), sources, outputs, config
    pyproject.toml              uv project; `ifit` is still a local path (to become a pinned fork commit)
    tools/measure_poll.py       treadmill poll-rate test
    config.example.toml         device address, thresholds, port, incline limits
    tests/                      pytest: speed mapping, EMA, belt-stopped, stale watchdog, write allowlist, socket
  GTRunV.sln                    (Phase 2)
  src/GTRunV.Core/        net48 pure logic: models, parsers, gait mapping, incline limiter, course loader, FIT writer, config
  src/GTRunV.Sensors/     net48 ISensorSource + IfitBridgeSource (socket client), SimulatedSource, SensorHub
                                (deferred: FTMS, RSC, BLE HR and ANT+ sources)
  src/GTRunV/             net48 SHVDN Script: RunnerScript (onTick), LocomotionController, SteeringProvider
                                (Manual/Autopilot), CourseRunner, InclineController, Hud, Menus, ActivityRecorder glue
  tools/GTRunV.SensorTool/ net48 console: scan, connect, print live data, --set-incline test (explicit flag)
  tests/GTRunV.Core.Tests/ xUnit (net48)
  deploy.ps1               build, then copy DLLs to <GTA dir>\scripts (GTA path from a local, git-ignored file)
  .gitignore               ignores reference/, .venv, build output, the local GTA-path file, activation secrets
```
Write `.gitignore` **before** `git init`. This repo currently holds a 149 MB `reference/` copy, including the
closed-source GTBikeV DLLs and a full `.venv`; it must never be committed, and the GTBikeV binaries are not
redistributed.

`ifit-main` has no git history but contains our Windows fixes. Put it in a fork of `ianchi/ifit` and depend on
a pinned commit; a `C:\Users\...` path dependency works on this PC only.

The treadmill activation code is a secret: keep it in a
git-ignored local config, never in a committed file.

## Core design

### 1. Sensor layer (`GTRunV.Sensors`)
- `ISensorSource` raises samples into a `SensorHub` that holds the latest
  `RunnerData { SpeedMps, TotalDistanceM?, CadenceSpm?, HeartRate?, TreadmillInclinePct?, Timestamp, Source }`.
  Access is thread-safe through a lock or a swapped immutable record. **BLE, ANT and socket callbacks
  never call game natives**; the game tick reads the snapshot.
- **`IfitBridgeSource`** (primary for our hardware): a TCP client to the Python bridge's `socket` mode;
  parses the JSON lines above into `RunnerData`. If the socket drops, a line says `"stale":true`, or no line
  arrives for 2 s, it marks the source stale and the game falls back to idle (belt stopped) until it reconnects.
- Each data field gets a priority per source, as GTBikeV does with its
  `Power/Cadence/HeartRate/RunningSpeed` "Auto" device config. Speed priority: iFit bridge, then FTMS,
  then RSC, then ANT FE-C, then ANT SDM, then simulated.
- *The FTMS, RSC, BLE HR and ANT+ sources below are deferred until someone has the hardware to test them.*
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
- **Simulated**: keyboard keys raise and lower speed. Used for development and in-game testing without a
  treadmill.
- Speed smoothing and the "belt stopped" detector follow the rules in **The iFit bridge**.
  (The bridge already does this for iFit; native sources do it here.)

### 2. Locomotion: speed to on-foot movement (`LocomotionController`), the highest-risk piece
- **Gait selection with hysteresis** from the smoothed speed: idle, walk, or run (thresholds
  configurable), and sprint. **Walk up to 4.0 mph, jog from 4.1 mph, sprint from 8 mph** (the user's
  definition). The hysteresis must be under 0.1 mph, the console's step, so both speeds get the right gait.
- **Clipset** per gait and ped gender, loaded with `REQUEST_CLIP_SET` and applied with
  `SET_PED_MOVEMENT_CLIPSET`. Examples: `move_m@generic` / `move_f@generic` for walking, `move_m@jog@` /
  `move_f@runner` for running. This is the same idea GTBikeV uses.
- **Continuous speed control**: the ped is always driven by a movement task. Each tick,
  `SET_PED_DESIRED_MOVE_BLEND_RATIO` sets the move blend ratio, taken from a **calibration table** (blend
  ratio against measured ground speed, per clipset). A small closed-loop correction then trims it with
  `SET_PED_MOVE_RATE_OVERRIDE`, clamped to about [0.8, 1.15] so the animation still looks right. The loop
  measures horizontal ground speed from position deltas and uses a low gain.
- **Built-in calibration command** (debug menu): on a flat road it sweeps the blend ratio from 1.0 to
  3.0 for each clipset and writes the measured speeds to `calibration.json`. Default values ship with the
  mod.
- **Which distance is "truth"**: the activity's distance and pace come from the treadmill, using the
  device's total distance when it reports one and integrated belt speed otherwise. Movement in the game
  is a best-effort visual match and is shown separately in the debug overlay.
- **Player safety in the game**: refill stamina every tick (`RESTORE_PLAYER_STAMINA`), keep the wanted
  level at 0, optionally make everyone ignore the player, optionally disable ragdoll so cars do not knock
  you over, and disable the on-foot movement, sprint and jump controls while the mod is active (camera
  look stays enabled).

### 3. Steering (`ISteeringProvider`): how the movement task is issued
- **Manual**: the character runs where the gameplay camera looks; the mouse, the right stick or A/D
  nudge the camera heading. Every ~250 ms, `TASK_GO_STRAIGHT_TO_COORD` is sent toward a point about 15 m
  ahead along that heading.
- **Autopilot ("carrot following")**: set a GPS route to the current target, then sample a lookahead
  point about 30–50 m ahead with `GET_POS_ALONG_GPS_TYPE_ROUTE`, and send
  `TASK_FOLLOW_NAV_MESH_TO_COORD` toward it. The navmesh is only loaded near the player, so long navmesh
  paths are avoided. A waypoint with `Routed:"False"` gets a straight-line `TASK_GO_STRAIGHT_TO_COORD`
  instead, for off-road segments, matching GTBikeV's meaning. If the character makes no progress for
  several seconds, it is unstuck (re-tasked, then teleported a short distance forward).
- Autopilot targets: the map waypoint, random destinations (from `DestinationList` or road nodes), or a
  course.
- A hotkey switches between the modes at any time, like GTBikeV's NumPad1 autopilot toggle.

### 4. Courses (`CourseLoader` in Core, `CourseRunner` in the script)
- Parse the GTBikeV JSON exactly (all fields above) and the `courses.json` index. Default the list
  filter to `Type` containing `"run"`, with a "show all" toggle.
- Course folders come from config. By default they include the mod's own `ModSettings\GTRunV\Courses`
  and the GTBikeV `ModSettings` folder under **both `GTAV Enhanced` and `GTA V`**, so installed GTBikeV courses and
  route-builder output appear automatically.
- `CourseRunner`: teleport to `StartPoint`, spawn the `Props` (banners or gates), draw checkpoints and
  markers using `WayPointConfig` or the defaults, show the route on the minimap with
  `START_GPS_MULTI_ROUTE`, advance waypoints within `CloseByRange` (default 20 m), and on completion show
  a summary.
- **Resume and partial runs:** most `run` courses are 3.6–7.7 km in a straight line between waypoints, so
  progress is saved and a course can start from any waypoint.

### 5. Incline control (`InclineController`), opt-in
- Game grade is sampled ahead of the runner from ground Z (`GET_GROUND_Z_FOR_3D_COORD` at about 10 m and
  20 m) and smoothed over about 5 s.
- Target = grade × `InclineScale` (default 1.0), clamped to [`MinInclinePct` (default 0),
  `MaxInclinePct` (default 10)] and to the device's Supported Inclination Range. A command is sent only
  when the change is at least 0.5 % and at least `InclineMinIntervalSec` (default 10 s) has passed since
  the last one.
- **For our iFit treadmill, incline is sent through the bridge** (`{"cmd":"set_incline","pct":N}`), which
  calls `client.set_incline(N)` on its open connection.
  For standard FTMS, it uses the FTMS Control Point as above. Either way
  the limiter and the no-speed rule are identical.
- Off by default. A `DryRun` option logs the commands without sending them. When the mod is deactivated
  or exits cleanly, incline returns to `ResetInclinePct` (default 0). If the game crashes or the socket drops,
  the **bridge** performs that reset after 10 s. If Bluetooth is lost, nothing can be sent: the incline stays
  where it is, and the bridge says so on the console.

### 6. HUD, menus and config
- HUD: pace (min/km or min/mi), speed, distance, elapsed time, HR, cadence, game grade and treadmill
  incline, gait, and source status. There is also a debug overlay (target speed against measured speed,
  blend ratio, rate override, current task). Units can be metric or imperial.
- LemonUI menu (F5 by default): activate/deactivate, sensors (scan and pick per function), mode, course
  or destination, incline control settings, character/ped choice, and end activity (save or discard).
- Config file `Documents\Rockstar Games\GTAV Enhanced\ModSettings\GTRunVConfig.ini`, read with SHVDN
  `ScriptSettings`, in sections like GTBikeV's: `[MAIN]` (keys, units, debug), `[USER]` (weight, ped),
  `[DEVICES]` (bridge host/port, BLE addresses / ANT ids, 0 = first found), `[LOCOMOTION]` (thresholds,
  clipsets), `[INCLINE]`, `[COURSES]` (folders, `InitialGPSPointLat/Long`).

### 7. Activity recording (`ActivityRecorder` in Core)
- The FIT file uses `sport=running`, `sub_sport=virtual_activity`, with records at 1 Hz: distance (from
  the treadmill), speed, HR, cadence, altitude (game Z), and lat/long mapped from game X/Y through
  `InitialGPSPointLat/Long`, as GTBikeV does. It has a lap at course completion and an automatic pause
  while the belt is stopped. Files are saved under `Documents\Rockstar Games\GTAV Enhanced\GTRunV\Activities\`.

---

## Phase 1 — MVP: treadmill → virtual controller (no game modding)

**Goal:** prove the experience is fun and the speed→gait feel is right, with the least possible code and
zero C#. An analogue stick gives graded speed, so the MVP can test feel; the game still decides how stick
deflection maps to walking and running, and accurate speed is Phase 2's job.

**Steps**
1. **Prepare the game and repo.** Done, except: check that ScriptHookV loads (needed for Phase 2), and fork
   `ifit` and pin it (needed before anyone else can install this).
2. **Measure the treadmill. Done 2026-12-26** with `bridge/tools/measure_poll.py`; results are in **The iFit
   bridge**. Not yet seen: warmup (`Mode` 10), the safety key (`Mode` 8), and jogging speeds.
3. **Config. Done.** `config.example.toml`, copied to a git-ignored `config.local.toml`. No activation code.
4. **Bridge core. Done.** The treadmill is polled on its own thread; the output loop decides staleness itself,
   so a hung read cannot hold input down.
5. **`--mode pad` and `--mode keys`. Done.** `keys` moved the avatar in the game with `--sim`
   (2026-12-26). Still to try: `keys` with the treadmill, and `pad` at all. The stick table is a guess.
6. **Safety. Done.** Panic key (`End`), release on every exit path, live status line.
7. **README. Done.**
8. **Try GTBikeV 0.8's running mode for comparison**, if it runs on Enhanced. `ifit relay` on a second
   computer could feed it, but that relay is untested with real equipment, so time-box this to an evening.

**Validation**
- `pytest` in `bridge/tests`, on synthetic series with a fake clock: speed→stick and speed→state mapping, EMA,
  belt-stopped rules, and the **stale watchdog** (disconnect, read error and hung read each release input
  within 2 s). No hardware needed.
- Dry run with `--sim` (speed ramp 0→3 m/s): the stick moves smoothly in a gamepad tester and returns to
  centre at zero.
- With the **real treadmill** and GTA V in Story Mode: walking moves the avatar, and faster walking visibly
  moves it faster. It stops within ~2 s of the treadmill **reporting** pause or zero speed (belt slowdown is
  extra). Turning off Bluetooth mid-walk stops it within ~2 s. The panic key stops all input immediately.
- **Decision gate:** is this fun enough, does the speed mapping feel right, and does it offer enough over
  GTBikeV's running mode to justify Phase 2? If not, stop here or iterate on the mapping only.

---

## Phase 2 — Core mod: proportional on-foot locomotion (SHVDNE)

**Goal:** a real mod that drives the player ped at a **proportional** speed from live telemetry over the
bridge socket, with manual steering, a HUD, a menu and config. This is the usable product. Maps to Core
design sections 1–3 and 6.

**Steps** (each ends with something runnable; order is risk-first)
1. **Scaffold the solution.** `GTRunV.sln` with `GTRunV.Core`, `GTRunV.Sensors`, `GTRunV` (v3 API),
   `tools/GTRunV.SensorTool`, `tests/GTRunV.Core.Tests`; `deploy.ps1` reading the GTA path from a
   git-ignored file. Result: an empty script that loads under SHVDNE on Enhanced, shows a
   notification and opens an empty LemonUI menu.
2. **Locomotion spike with `SimulatedSource`** (highest risk, so first). Implement
   `LocomotionController`: clipset load/apply, blend-ratio from a calibration table, the closed-loop
   rate-override trim, and the calibration command. Tune gait thresholds and hysteresis. **Fallback if
   blend ratio can't be driven reliably on the player ped:** inject control input
   (`SET_CONTROL_NORMAL` on `MoveUpDown` with a partial value for walking, `Sprint` for sprinting), still
   trimmed by the rate override — essentially the MVP's idea but inside the mod with finer values.
   **Time box: one week. Pass mark:** on flat ground, measured speed within ±10 % of target from 3 to
   15 km/h, no gait flicker, and a recorded top speed. If neither approach passes, stop and reassess before
   building steps 3–4.
3. **Bridge source + socket mode.** Add `--mode socket` to `gtrun_bridge.py` (serve the JSON lines) and
   `IfitBridgeSource` in `GTRunV.Sensors` (TCP client → `SensorHub`), with stale-source fallback to idle.
   `SensorTool` connects to the bridge and prints live `RunnerData`.
4. **Manual mode, HUD, menu, config.** `SteeringProvider` (Manual), the LemonUI menu (activate, pick
   source, units), the HUD, and `GTRunVConfig.ini`. Player-safety natives (stamina, wanted level,
   control suppression) enabled here.

**Validation**
- **Unit tests** (`GTRunV.Core.Tests`): gait hysteresis and the speed→blend-ratio interpolation; the
  bridge JSON-line parser on crafted payloads (including missing optional fields and a dropped/partial
  line); config parsing.
- **SensorTool + bridge, no game:** start the bridge in `socket` mode against the real treadmill, run
  `SensorTool`, confirm live speed/distance/incline match the treadmill console within rounding, and that
  killing/restarting the bridge makes the source go stale then recover.
- **In game with `SimulatedSource`:** a speed ramp 3→15 km/h gives a walk→run transition without flicker;
  the debug overlay shows measured ground speed within ~±10 % of target on flat ground; manual steering
  follows the camera.
- **Stale data:** killing the bridge, or turning off Bluetooth while the bridge runs, idles the avatar within
  ~2 s.
- **In game with the real treadmill through the bridge:** a short walk/run session where the avatar's
  gait tracks the belt, stopping the belt idles the avatar within ~2 s, and the panic/deactivate path
  restores normal control. **Decision gate:** locomotion quality good enough to add navigation/courses?

---

## Phase 3 — Full GTBikeV-grade: autopilot, courses, FIT, incline

**Goal:** feature parity with GTBikeV, for running. Maps to Core design sections 3 (autopilot), 4, 5 and 7.
Each step is a project of its own; re-check that it is worth doing before starting it.

**Steps** (in order; each shippable)
1. **Autopilot** (`SteeringProvider` Autopilot): map waypoint and random destinations first (carrot
   following over navmesh, off-road straight lines, stuck recovery), then course targets.
2. **Courses** (`CourseLoader` + `CourseRunner`): parse all GTBikeV course JSON and `courses.json`,
   default-filter to `Type` containing `"run"`, read from both the mod's and GTBikeV's folders, run a
   course (teleport to start, props, checkpoints, minimap route, waypoint advance, resume from any
   waypoint, completion summary).
3. **FIT activity recording** (`ActivityRecorder`): 1 Hz records, treadmill distance as truth, auto-pause
   on belt stop, lap on course completion, game X/Y→lat/long mapping, save under `GTRunV\Activities\`.
4. **Incline control** (`InclineController`), opt-in: game-grade sampling, the limiter (clamp, step,
   rate), `DryRun`, reset on exit; sent via the bridge's `set_incline`. This is the first step that loads the
   activation code. Includes the bridge-side reset after a game crash. **Never emits a speed/start/stop command.**
5. **Polish:** running outfits and ped selection, sidewalk offset for autopilot, bots, localisation
   (optional).

**Deferred until someone has the hardware to test it:** `FtmsTreadmillSource`, `RscFootPodSource`,
`BleHeartRateSource`, `AntSdmSource`, `AntFecTreadmillSource`, `AntHrmSource`, FTMS incline control, and their
priority ordering (Core design section 1).

**Validation**
- **Unit tests:** the incline limiter (clamping, step size, rate limit, and that it
  only ever emits `set_incline`); the bridge wrapper (writes nothing but `Incline`); course
  loader **parses all 40 files in `reference-gtbv/courses-master/courses/` and `api/courses.json`**; FIT
  writer output decodes cleanly with the FIT SDK decoder.
- **In game (simulated source first):** autopilot to a map waypoint; completing a `"run"` course (Alamo
  Sea, id 1); a saved FIT file that opens in GoldenCheetah or fitfiletools; incline commands checked in
  `DryRun` logs before enabling them.
- **On the real treadmill:** a 10-minute walk/run session comparing the treadmill console distance
  against the FIT file; `--set-incline 2` (via `SensorTool` or the opt-in control path) tested **only
  with someone at the treadmill**, honouring the device's incline limits and the no-speed rule.

---

## Cross-cutting notes

- **Safety is enforced in two places:** the bridge connects read-only until incline is enabled, then
  refuses anything but clamped `set_incline`, and the
  mod's `InclineController` is the only thing allowed to request incline. Belt speed and start/stop are
  never sent from software.
- **Secrets:** the treadmill's activation code lives only in a git-ignored local config, never committed.
- **Keep this file current:** update the phase checklists and the roadmap table as milestones finish.
- **Status (2026-12-26):** Phase 1 code is written and unit-tested, and reads the real treadmill. Next: install
  the ViGEmBus driver, run the in-game checks under Phase 1 **Validation**, tune the stick table, then take
  the decision gate.
