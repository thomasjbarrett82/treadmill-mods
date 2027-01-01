# AGENTS.md

This file provides guidance to code agents when working with code in this repository.

One bridge program reads an iFit treadmill over Bluetooth, and a separate mod per game moves the character at the belt's pace:

```
treadmill --BLE--> bridge (.NET 10) --JSON lines on 127.0.0.1:47800--> mod in the game
```

`PLAN.md` has the design decisions, measurements and status. Keep it current when milestones finish.

## Safety rules (never break these)

- The bridge must never set the belt's speed or start/stop it. The only thing it may ever write to the treadmill is a
  clamped incline, and only when incline control is on in both the bridge config and the mod. `IFitBleClient` *can* set the
  speed, so in the bridge only `Treadmills.cs` may drive it (`CodeFinder.cs` uses it to try activation codes, nothing else).
- Without incline control the bridge connects without the activation code. Tests check what is written.
- `GameMessage.cs` refuses any unknown message or field and the sender is disconnected. Do not loosen this.
- Never kill `treadmill-bridge.exe`: it may be putting the incline back. Stop it with End, Ctrl+C, or the event
  `Local\TreadmillBridge.Stop.<port>`.
- Running the bridge without `--sim` connects to the real treadmill. Use `--sim` when trying things out.
- The activation code is secret. It lives only in `bridge/config.local.toml` (git-ignored); never print it.

## Commands (PowerShell, from the repo root)

```powershell
# Bridge
dotnet test bridge\Bridge.slnx
dotnet test bridge\tests\Treadmill.Bridge.Tests --filter "FullyQualifiedName~InclineTests"   # one class or test
bridge\start.ps1 --sim                                  # build and run with a simulated treadmill
dotnet run --project bridge\src\IFit.Cli -- scan        # the ifit tool

# GTA and Red Dead mods: the tests do not need the game
dotnet test mods\gta5\tests\GTRunV.Core.Tests
dotnet test mods\gta4\tests\GTRunIV.Core.Tests
dotnet test mods\rdr2\tests\RedDeadRun2.Core.Tests
dotnet test mods\gta5\tests\CourseBuilder.Tests        # the course builder; also in mods\gta4 and mods\rdr2
dotnet run --project mods\gta4\src\CourseBuilder -- --folder <temp>  # try it without touching the user's own courses; also gta5, rdr2
dotnet build mods\gta5\src\GTRunV -c Release            # needs the game and its script hook installed; -p:GtaDir=... if elsewhere

# Skyrim, Cyberpunk and Witcher 3 mods (C++23, CMake, vcpkg; needs Visual Studio's C++ workload; the first build takes minutes)
mods\skyrim\build.ps1 -Test                             # builds the plugin and runs all tests; there is no test filter
mods\cyberpunk\build.ps1 -Test                          # the same for Cyberpunk; -NoPlugin leaves out the plugin itself
mods\witcher3\build.ps1 -Test                           # the same for The Witcher 3, also with -NoPlugin
mods\witcher3\build\course-builder.exe --folder <temp>  # its course builder, without touching the user's own courses; also in mods\cyberpunk\build and mods\skyrim\build

# Build the bridge and a mod, and install the mod into the game (which must be closed)
mods\<game>\deploy.ps1

# Releases: a zip per mod in dist, for people without the source
release\release.ps1 <game> -Trial                       # of the files as they are now, to try
release\test-install.ps1 -Mod <game>                    # tests the installer with that zip, on made-up folders
release\release.ps1 <game> -Publish                     # tags the pushed commit and makes a draft on GitHub: only when the user asks
```

There is no separate linter; the C# projects under `bridge` and `mods/*/src` treat warnings as errors.

Some tests are skipped unless something is present: `GTRUN_TEST_BRIDGE` (path of `treadmill-bridge.exe`) for starting and
stopping a real bridge; `GTRUN_TEST_PORT` (GTA mods; port of a bridge running with `--sim`); `GTAIV_DIR` / `SKYRIM_DIR` / `CYBERPUNK_DIR` / `WITCHER3_DIR` for
the map tests, if the game is not in Steam's usual folder.

## Architecture

**Bridge** (`bridge/src/Treadmill.Bridge`). `Program.cs` wires it up and runs the 50 ms output loop. Two threads of work:

- `TreadmillSource` (`Sources.cs`) has its own task: it polls the treadmill, reconnects, and carries out incline requests
  between reads. `SimSource` replaces it with `--sim`.
- The output loop asks `SpeedTracker` for the smoothed speed (0 if stopped or stale, even if the polling hangs) and calls
  `GameServer`, which sends readings to the mods and passes their messages to `GameSession`. That counts distance and time,
  records FIT/TCX (`Activity.cs`) and turns the game's slope into incline requests (`InclineFollower.cs`).

`IFit.Core` is a C# port of ianchi/ifit; `golden.json` in its tests is recorded output of the original that the port must
reproduce. `bridge/IFIT.md` lists the deliberate differences.

**Releases** (`release/`). Each mod has its own version and tag (`gta4-v1.0.0`). `release.ps1` builds in a git worktree at a neutral path, so that no local file or
path gets in, and runs on the user's PC, as the C# mods compile against the installed script hooks. `install.ps1` is the same for every mod and runs on players' PCs in Windows
PowerShell 5.1; `mods/<game>/mod.psd1` says what is different.

- Keep `mod.psd1`, the files that `release.ps1` stages, and `deploy.ps1` in step. To release, raise the version in `mod.psd1` and in the `.csproj` or `CMakeLists.txt`
  (also `Plugin.cpp` for Cyberpunk), and in `bridge/Directory.Build.props` if the bridge changed: the installer never replaces a newer bridge.
- All released mods share one bridge in `%LOCALAPPDATA%\Treadmill Bridge`, so **a newer bridge must keep accepting the messages of older mods**.
- `SkyRun.dll` is released under the GPL, and the Witcher mod may not be sold. Do not ship the `ifit` tool: it can set the belt's speed.

**Protocol** (`protocol/README.md`). `protocol/samples/*.jsonl` is read by the tests of the bridge and of every mod, so a
protocol change means updating the README, the samples, the bridge and every mod.

**Mods** (`mods/gta5` GTRunV, `mods/gta4` GTRunIV, `mods/skyrim` SkyRun, `mods/cyberpunk` CyberRun, `mods/witcher3` WitcherRun, `mods/rdr2` Red Dead Run 2). They share the bridge but deliberately no framework.
All have the same shape and mostly the same file names:

- `Core/` must not depend on the game. It is what the tests compile, so put testable logic there.
- Outside `Core/`: `Runner` (per-tick entry point), `Navigator` (autopilot and courses), `Mover` (moves the character),
  `LookCamera`, `ModMenu` (`ModMenu.Bridge` edits the bridge's config).
- `Core/BridgeHost` starts and stops the bridge process, `BridgeClient` is the connection, and `BridgeSession` repeats the
  session's state after a reconnect.

Code that exists more than once and must be kept in step:

- Many `Core/` files of GTRunV and GTRunIV are identical apart from the namespace (`BridgeClient`, `BridgeHost`,
  `BridgeSession`, `CourseProgress`, `IniFile`, `Roads`, `Sidewalks`, `Telemetry`, `Units`). Red Dead Run 2 has the same ones except `Sidewalks`, and its menu and keyboard come from GTRunIV. SkyRun, CyberRun and WitcherRun have C++
  versions of most, which are identical to each other apart from the namespace and Skyrim's units.
- `bridge/src/Shared/BridgeConfig.cs` is compiled into the bridge, both GTA mods and Red Dead Run 2, so it must also build for .NET
  Framework 4.8. `Core/BridgeConfig.*` in the Skyrim, Cyberpunk and Witcher 3 mods is its C++ version.

Platform constraints:

- GTRunV: .NET Framework 4.8, x64, ScriptHookVDotNet v3 API on GTA V *Enhanced*. Natives and that API only, no memory
  patterns of our own.
- GTRunIV: .NET Framework 4.8, **x86**, and the DLL's name must end in `.net.dll` or ScriptHookDotNet ignores it.
- SkyRun: SKSE plugin on CommonLibSSE-NG. New `.cpp` files are picked up by globs in `CMakeLists.txt`.
- CyberRun: a RED4ext plugin (`Plugin.cpp`, all logic) and a Cyber Engine Tweaks script (`lua/`, only reads, obeys and draws), which
  exchange JSON once a frame (`Core/Frame.h`). Only `Plugin.cpp` knows RED4ext. `tests/fakegame.lua` refuses game functions it does not have,
  so add new ones there, after checking them against the game's real scripts.
- Red Dead Run 2: .NET Framework 4.8, x64, ScriptHookRDR2DotNet-V2 2.2.0, whose DLL the build needs (`-p:RdrDir=...`). Some of its native declarations are wrong
  (`bool*` is one byte, the game writes four): check them against the native database, and call by hash where they are.
  Its `Vector3` does not fit where the game writes a position: use `GameVector`. The game ignores the animation rate, so speed is set by blend (`Core/SpeedCurve`).
- WitcherRun: the same split, on TW3SE: a plugin (`Plugin.cpp`, the only file that knows TW3SE) and its Lua 5.4 script. TW3SE's licence is
  noncommercial, so its headers are downloaded by CMake and never copied into this repo.
- Every mod has a course builder: a program with a local web page. The page (`mods/shared/course-builder/web`) is the same for all, but there are two servers
  behind it, which must be kept in step: C++ in `mods/shared/course-builder` (Skyrim, Cyberpunk, Witcher 3) and C# in its `dotnet` folder (both GTAs, Red Dead). So a change
  to what the page asks for means changing `Api.cpp` and `dotnet/Api.cs`, and testing all six. Each mod's `src/CourseBuilder` only reads and draws its game (`Game.cpp` or
  `Game.cs`), and compiles in the mod's own path finder, so that the preview is the autopilot's own way. In C++, `Mod.h` adapts the mod: Skyrim's converts its units, as the
  shared part works in metres. Logic goes in the server, where it is tested; `web/` only draws and edits. They must listen on 127.0.0.1 only, keep checking the host and the
  token, and write only course files in their folder.
- GTA V and Red Dead Redemption 2 tell only scripts where their roads are, so the mod saves them for the builder (`MapSaver`, `Core/RoadSurvey`, `Core/RoadBook`).
  Both maps come with the mods (`mods/gta5/map`, `mods/rdr2/map`), installed as `roads.default.txt`; the user's own `roads.txt` goes first and is never overwritten.

## Domain facts

- Walk up to 4.0 mph, jog from 4.1, sprint from 8. Hysteresis must stay under 0.1 mph, the console's step.
  Except in Red Dead Run 2, where walking ends at the game's own measured full walk: up to 3.1, jog from 3.2, sprint from 8.
- Walking matches the belt. Jogging and sprinting are deliberately faster in the game than on the belt; displayed and
  recorded figures always come from the treadmill.
- On this treadmill `Kph` (the target speed) is the usable reading: `CurrentKph` always reads 0.
- `reference/` (git-ignored) holds third-party material. The GTBikeV DLLs there are closed source: do not decompile, copy
  or redistribute them.
