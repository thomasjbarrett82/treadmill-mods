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

What the reference folder shows (`reference-gtbv/`, a **sibling** folder, never committed to this repo):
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

Design decisions made with the user: support all input types (via the iFit bridge for our treadmill,
plus native BLE FTMS / BLE RSC foot pod / ANT+ and a simulated source for standard hardware); provide
**both** autopilot and manual steering; make **incline control opt-in with limits**; and **never control
belt speed or start/stop the belt** (safety — confirmed on the real device: `Kph=0` is rejected below
the 0.8 km/h minimum, and starting the belt is a real physical action).

## Phased roadmap (overview)

| Phase | Name | What it is | Game modding? | Rough size | Proves |
| :---- | :--- | :--------- | :------------ | :--------- | :----- |
| **1** | **MVP** | Python bridge reads the treadmill and injects **keystrokes** into GTA V (idle / move / sprint). | None | Hours | Is treadmill-driven walking in GTA actually fun? Is the speed→gait feel right? |
| **2** | **Core mod** | A real **ScriptHookVDotNet** mod drives the player ped with **proportional** speed from live telemetry over a localhost socket; manual steering, HUD, config. | Yes (SHVDN) | Weeks | Smooth, proportional on-foot locomotion and a usable product. |
| **3** | **Full GTBikeV-grade** | Autopilot, GTBikeV courses, FIT activity recording, opt-in incline control, ANT+, polish. | Yes | Weeks+ | Feature parity with GTBikeV, for running. |

The MVP exists to de-risk the single biggest unknown cheaply — whether the experience is worth building
a full mod for — before writing any C#. Phases 2 and 3 are the full mod; their detailed design is in
**Core design** below, and their steps are in **Phase 2** and **Phase 3**.

## The iFit bridge (shared by all phases)

A small Python program in this repo that depends on the `ifit` package and turns the treadmill into a
simple, game-agnostic telemetry source. One program, two modes:

- `--mode keys` (Phase 1): map speed to keystrokes (see Phase 1).
- `--mode socket` (Phase 2+): serve line-delimited JSON telemetry on `127.0.0.1` for the mod to read.

How it reads the treadmill:
- Connects with the device address and the saved activation code, and **subscribes to notifications**
  (the `ifit` client's `start_watch`/monitor stream) rather than polling one-off `get`s — a one-off
  `get` can read `CurrentKph: 0` even while the belt moves, but the notification stream is live.
- Computes `speed_mps` from `CurrentKph` (fallback `Kph`), applies an exponential moving average over
  ~1 s, and runs a **belt-stopped** detector (below 0.3 m/s for ~2 s).
- Reconnect hygiene learned on Windows: leave a few seconds between connect attempts; a clean disconnect
  on exit avoids a stale GATT handle that stalls the next connect.

Socket protocol (mode `socket`), telemetry bridge→game, one JSON object per line:
```json
{"t":1735249200123,"speed_mps":1.61,"distance_m":42.0,"incline_pct":2.0,"cadence_spm":null,"hr":null,"source":"ifit","belt_moving":true}
```
Optional control game→bridge (Phase 3 incline only), one JSON object per line:
```json
{"cmd":"set_incline","pct":2.0}
```
**The bridge only ever accepts `set_incline`, clamps it to a configured range, and refuses any speed or
start/stop command** — the safety rule is enforced in the bridge, not just the game. For iFit, the
bridge fulfils `set_incline` with `ifit set <addr> <code> Incline=<pct>`.

## Tech stack

- **Phase 1 (MVP):** Python 3.11 (same interpreter as `ifit`), the `ifit` package as a dependency, and
  **`pydirectinput`** (or a thin `ctypes` `SendInput` wrapper) for **scancode** key injection — GTA V
  reads DirectInput and ignores high-level key events, so scancodes are required.
- **Phases 2–3 (mod):** C#, **.NET Framework 4.8**, **ScriptHookVDotNet v3**, the same stack as GTBikeV.
  **LemonUI.SHVDN3** for menus. **Newtonsoft.Json** for course files and the bridge protocol. The
  **Garmin FIT SDK** (NuGet `Garmin.FIT.Sdk`) for activity files.
- For **standard** hardware (not our iFit): BLE through the WinRT APIs (`Windows.Devices.Bluetooth`) via
  NuGet `Microsoft.Windows.SDK.Contracts`, in-process; GTBikeV's `BLE_Receiver` proves this works. ANT+
  through the ANT Windows SDK managed wrapper (`ANT_NET.dll` / `ANT_WrappedLib.dll`).
- Sensor code lives in its own library with **no SHVDN dependency**, so it can be tested outside the game
  with a console tool.

## Solution layout (new, at the repo root `gtav-treadmill/`)

```
gtav-treadmill/
  PLAN.md
  README.md
  bridge/                       Python: the iFit bridge (Phases 1 + 2)
    gtrun_bridge.py             --mode keys | socket; depends on the `ifit` package
    pyproject.toml              declares the `ifit` dependency (path/editable) + pydirectinput
    config.example.toml         device address, thresholds, port, incline limits
    tests/                      pytest: speed→state mapping, EMA, belt-stopped, socket framing
  GTRunV.sln                    (Phase 2)
  src/GTRunV.Core/        net48 pure logic: models, parsers, gait mapping, incline limiter, course loader, FIT writer, config
  src/GTRunV.Sensors/     net48 ISensorSource + IfitBridgeSource (socket client), FtmsTreadmillSource,
                                RscFootPodSource, BleHeartRateSource, AntSdmSource, AntFecTreadmillSource,
                                AntHrmSource, SimulatedSource, SensorHub
  src/GTRunV/             net48 SHVDN Script: RunnerScript (onTick), LocomotionController, SteeringProvider
                                (Manual/Autopilot), CourseRunner, InclineController, Hud, Menus, ActivityRecorder glue
  tools/GTRunV.SensorTool/ net48 console: scan, connect, print live data, --set-incline test (explicit flag)
  tests/GTRunV.Core.Tests/ xUnit (net48)
  deploy.ps1               build, then copy DLLs to <GTA dir>\scripts (GTA path from a local, git-ignored file)
  .gitignore               ignores build output, the local GTA-path file, and activation secrets
```
`git init` at the start. `reference-gtbv/` is a sibling folder outside this repo and is never committed;
the GTBikeV binaries are not redistributed. The treadmill activation code is a secret: keep it in a
git-ignored local config, never in a committed file.

## Core design

### 1. Sensor layer (`GTRunV.Sensors`)
- `ISensorSource` raises samples into a `SensorHub` that holds the latest
  `RunnerData { SpeedMps, TotalDistanceM?, CadenceSpm?, HeartRate?, TreadmillInclinePct?, Timestamp, Source }`.
  Access is thread-safe through a lock or a swapped immutable record. **BLE, ANT and socket callbacks
  never call game natives**; the game tick reads the snapshot.
- **`IfitBridgeSource`** (primary for our hardware): a TCP client to the Python bridge's `socket` mode;
  parses the JSON lines above into `RunnerData`. If the socket drops, it marks the source stale and the
  game falls back to idle (belt stopped) until it reconnects.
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
- **Simulated**: keyboard keys raise and lower speed. Used for development and in-game testing without a
  treadmill.
- Speed is smoothed with an exponential moving average over about 1 s, and there is a "belt stopped"
  detector (below 0.3 m/s for 2 s). (The bridge already does this for iFit; native sources do it here.)

### 2. Locomotion: speed to on-foot movement (`LocomotionController`), the highest-risk piece
- **Gait selection with hysteresis** from the smoothed speed: idle, walk, or run (thresholds
  configurable, defaults around 7.5 km/h ±0.5), and sprint only above about 18 km/h.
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
  and **GTBikeV's `Documents\Rockstar Games\GTA V\ModSettings`**, so installed GTBikeV courses and
  route-builder output appear automatically.
- `CourseRunner`: teleport to `StartPoint`, spawn the `Props` (banners or gates), draw checkpoints and
  markers using `WayPointConfig` or the defaults, show the route on the minimap with
  `START_GPS_MULTI_ROUTE`, advance waypoints within `CloseByRange` (default 20 m), and on completion show
  a summary.

### 5. Incline control (`InclineController`), opt-in
- Game grade is sampled ahead of the runner from ground Z (`GET_GROUND_Z_FOR_3D_COORD` at about 10 m and
  20 m) and smoothed over about 5 s.
- Target = grade × `InclineScale` (default 1.0), clamped to [`MinInclinePct` (default 0),
  `MaxInclinePct` (default 10)] and to the device's Supported Inclination Range. A command is sent only
  when the change is at least 0.5 % and at least `InclineMinIntervalSec` (default 10 s) has passed since
  the last one.
- **For our iFit treadmill, incline is sent through the bridge** (`{"cmd":"set_incline","pct":N}`), which
  calls `ifit set ... Incline=N`. For standard FTMS, it uses the FTMS Control Point as above. Either way
  the limiter and the no-speed rule are identical.
- Off by default. A `DryRun` option logs the commands without sending them. When the mod is deactivated
  or exits cleanly, incline returns to `ResetInclinePct` (default 0).

### 6. HUD, menus and config
- HUD: pace (min/km or min/mi), speed, distance, elapsed time, HR, cadence, game grade and treadmill
  incline, gait, and source status. There is also a debug overlay (target speed against measured speed,
  blend ratio, rate override, current task). Units can be metric or imperial.
- LemonUI menu (F5 by default): activate/deactivate, sensors (scan and pick per function), mode, course
  or destination, incline control settings, character/ped choice, and end activity (save or discard).
- Config file `Documents\Rockstar Games\GTA V\ModSettings\GTRunVConfig.ini`, read with SHVDN
  `ScriptSettings`, in sections like GTBikeV's: `[MAIN]` (keys, units, debug), `[USER]` (weight, ped),
  `[DEVICES]` (bridge host/port, BLE addresses / ANT ids, 0 = first found), `[LOCOMOTION]` (thresholds,
  clipsets), `[INCLINE]`, `[COURSES]` (folders, `InitialGPSPointLat/Long`).

### 7. Activity recording (`ActivityRecorder` in Core)
- The FIT file uses `sport=running`, `sub_sport=virtual_activity`, with records at 1 Hz: distance (from
  the treadmill), speed, HR, cadence, altitude (game Z), and lat/long mapped from game X/Y through
  `InitialGPSPointLat/Long`, as GTBikeV does. It has a lap at course completion and an automatic pause
  while the belt is stopped. Files are saved under `Documents\Rockstar Games\GTA V\GTRunV\Activities\`.

---

## Phase 1 — MVP: treadmill → keystrokes (no game modding)

**Goal:** prove the experience is fun and the speed→gait feel is right, with the least possible code and
zero C#. Deliberately crude: the keyboard can only express **idle / move / sprint**, not proportional
speed (that is Phase 2's job).

**Steps**
1. Scaffold the repo: `git init`, add `.gitignore` (Python caches, `config.local.toml`, activation
   secret). Create `bridge/` with `pyproject.toml` declaring the `ifit` package as a path dependency
   (`ifit-main`) and `pydirectinput`.
2. Write `config.example.toml`: device `address`, `activation_code` (loaded from a git-ignored
   `config.local.toml`), `start_mps` (default ≈0.5), `sprint_mps` (default ≈2.6 ≈ 9.4 km/h), EMA window,
   and the key names (`forward="w"`, `sprint="shift"`).
3. In `gtrun_bridge.py --mode keys`: connect via the `ifit` client, subscribe to the notification stream,
   maintain the EMA speed and belt-stopped detector, and map smoothed `speed_mps` to a target **state**
   with hysteresis: `IDLE` (< start), `MOVE` (≥ start, < sprint), `SPRINT` (≥ sprint).
4. Drive the keyboard from the state with an edge-triggered key holder (press on enter, release on
   leave), using scancode `SendInput` via `pydirectinput`: `MOVE` holds `W`; `SPRINT` holds `W`+`Shift`;
   `IDLE` releases both. Re-assert held keys every ~500 ms (some games drop long holds).
5. Safety/robustness: a global **panic key** (e.g. `End`) that releases all keys and exits; release all
   keys on any exception or Ctrl+C; print the live state and speed to the console.
6. Write `README.md` MVP section: run GTA V in **windowed-borderless**, start Story Mode, stand the
   avatar in a safe spot, then run the bridge **with the same elevation as GTA** (if GTA runs as admin,
   run the bridge as admin, or `SendInput` won't reach it).

**Validation**
- `pytest` in `bridge/tests`: the speed→state mapping (including hysteresis around both thresholds), the
  EMA, and the belt-stopped detector, on synthetic speed series. No hardware needed.
- Dry run with the **simulated** speed (a `--sim` flag ramping speed 0→3 m/s) and a focused text editor:
  confirm `w` is typed while MOVE and `w`+held-Shift while SPRINT, and nothing while IDLE.
- With the **real treadmill** and GTA V in Story Mode: walking the belt moves the avatar forward;
  speeding past the sprint threshold makes it sprint; stopping the belt stops it within ~2 s. The panic
  key stops all input immediately.
- **Decision gate:** is this fun enough / does the speed mapping feel right enough to justify Phase 2? If
  not, stop here or iterate on thresholds only.

---

## Phase 2 — Core mod: proportional on-foot locomotion (SHVDN)

**Goal:** a real mod that drives the player ped at a **proportional** speed from live telemetry over the
bridge socket, with manual steering, a HUD, a menu and config. This is the usable product. Maps to Core
design sections 1–3 and 6.

**Steps** (each ends with something runnable; order is risk-first)
1. **Scaffold the solution.** `GTRunV.sln` with `GTRunV.Core`, `GTRunV.Sensors`, `GTRunV` (SHVDN v3),
   `tools/GTRunV.SensorTool`, `tests/GTRunV.Core.Tests`; `deploy.ps1` reading the GTA path from a
   git-ignored file. Result: an empty SHVDN script that loads and shows a notification in-game.
2. **Locomotion spike with `SimulatedSource`** (highest risk, so first). Implement
   `LocomotionController`: clipset load/apply, blend-ratio from a calibration table, the closed-loop
   rate-override trim, and the calibration command. Tune gait thresholds and hysteresis. **Fallback if
   blend ratio can't be driven reliably on the player ped:** inject control input
   (`SET_CONTROL_NORMAL` on `MoveUpDown` with a partial value for walking, `Sprint` for sprinting), still
   trimmed by the rate override — essentially the MVP's idea but inside the mod with finer values.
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
- **In game with the real treadmill through the bridge:** a short walk/run session where the avatar's
  gait tracks the belt, stopping the belt idles the avatar within ~2 s, and the panic/deactivate path
  restores normal control. **Decision gate:** locomotion quality good enough to add navigation/courses?

---

## Phase 3 — Full GTBikeV-grade: autopilot, courses, FIT, incline, ANT+

**Goal:** feature parity with GTBikeV, for running. Maps to Core design sections 3 (autopilot), 4, 5, 7,
and the standard-hardware sensors.

**Steps** (in order; each shippable)
1. **Autopilot** (`SteeringProvider` Autopilot): map waypoint and random destinations first (carrot
   following over navmesh, off-road straight lines, stuck recovery), then course targets.
2. **Courses** (`CourseLoader` + `CourseRunner`): parse all GTBikeV course JSON and `courses.json`,
   default-filter to `Type` containing `"run"`, read from both the mod's and GTBikeV's folders, run a
   course (teleport to start, props, checkpoints, minimap route, waypoint advance, completion summary).
3. **FIT activity recording** (`ActivityRecorder`): 1 Hz records, treadmill distance as truth, auto-pause
   on belt stop, lap on course completion, game X/Y→lat/long mapping, save under `GTRunV\Activities\`.
4. **Incline control** (`InclineController`), opt-in: game-grade sampling, the limiter (clamp, step,
   rate), `DryRun`, reset on exit; sent via the bridge's `set_incline` for iFit or FTMS Control Point for
   standard trainers. **Never emits a speed/start/stop command.**
5. **ANT+ and native BLE sources** for standard hardware: `FtmsTreadmillSource`, `RscFootPodSource`,
   `BleHeartRateSource`, `AntSdmSource`, `AntFecTreadmillSource`, `AntHrmSource`, with the priority
   ordering in section 1.
6. **Polish:** running outfits and ped selection, sidewalk offset for autopilot, bots, localisation
   (optional).

**Validation**
- **Unit tests:** FTMS Treadmill Data and RSC/HR parsers on byte payloads built from the Bluetooth spec,
  covering every flag combination; the incline limiter (clamping, step size, rate limit, and that it
  **never** emits a speed opcode / only ever emits `set_incline` or `SetTargetInclination`); course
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

- **Safety is enforced in two places:** the bridge refuses anything but clamped `set_incline`, and the
  mod's `InclineController` is the only thing allowed to request incline. Belt speed and start/stop are
  never sent from software.
- **Secrets:** the treadmill's activation code lives only in a git-ignored local config, never committed.
- **Keep this file current:** update the phase checklists and the roadmap table as milestones finish.
- **Status:** Phase 0 (this plan) done. Next action: Phase 1, Step 1 (scaffold `bridge/`).
