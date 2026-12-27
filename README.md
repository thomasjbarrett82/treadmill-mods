# GTRunV (working name)

Walk or run on an iFit treadmill to move your character in **GTA V Enhanced, Story Mode**.
See [PLAN.md](PLAN.md) for the roadmap.

A Python **bridge** reads the treadmill over Bluetooth, and a **mod** inside the game moves your character at
the matching pace: a walk up to 4.0 mph, a jog from 4.1 and a sprint from 8. You steer with the camera.

> **Never use this in GTA Online.** It needs BattlEye off, and simulated input can get you banned.

## Safety

- The bridge only reads from the treadmill. It connects without the activation code, so it cannot start,
  stop or change the speed of the belt. **Use the treadmill's own controls, and wear the safety key.**
- Stopping the bridge stops the avatar, **not the belt**.
- If readings stop for 2 seconds, all input is released.

## Setup

You need Windows, Bluetooth, [uv](https://docs.astral.sh/uv/), the .NET SDK, the `ifit` project in
`../ifit-main`, and these in the game folder:

- [ScriptHookV](https://www.dev-c.com/gtav/scripthookv/)
- [ScriptHookVDotNet Enhanced](https://github.com/Chiheb-Bacha/ScriptHookVDotNetEnhanced/releases)

Tested together: GTA V Enhanced 1.0.1158.16, ScriptHookV 3889.0/1158.13, SHVDN Enhanced 1.1.0.6. A game update
can break them, so hold back updates.

```powershell
.\deploy.ps1       # builds the mod and installs it; close GTA first. Game elsewhere? Add -GtaDir
cd bridge
uv sync
Copy-Item config.example.toml config.local.toml   # then set your treadmill's address
```

`uv run ifit scan` shows the address.

## Play

1. Turn BattlEye off: in the Rockstar launcher's settings, or with the Steam launch option `-nobattleye`.
2. Close the iFit app, which can hold the treadmill's Bluetooth connection.
3. In `bridge`, run `uv run python -m gtrun_bridge` and wait for `[connected]`.
4. Start Story Mode, stand somewhere open, and press **Home**.
5. Start the belt from the treadmill console at a slow walk.

To try it without the treadmill, add `--sim`. It speeds up to 9 mph over 30 seconds, slows down, pauses, walks,
loses its signal, and repeats.

| Key | What it does |
|---|---|
| Home | Follow the treadmill, or stop following |
| F9 | Menu |
| End | Stop following, and quit the bridge |

While the belt is stopped you have your normal controls back. While it is moving you, people ignore you and you
cannot get a wanted level; both can be turned off in the menu.

**Speeds:** walking matches the belt. Jogging and sprinting are faster in the game than on the belt, because GTA's
animations look slow at true speed. The speed, pace and distance on screen are always the treadmill's.

## Settings

- The menu, or `Documents\Rockstar Games\GTAV Enhanced\ModSettings\GTRunVConfig.ini`. Press Insert in the game to
  reload after editing, before using the menu, which saves over the file.
- `bridge\config.local.toml` for the treadmill address and speed smoothing.

## Troubleshooting

- **`Bridge not running` in the game:** start the bridge, and check that `port` in its config matches
  `BridgePort` in the mod's.
- **`No signal from treadmill`:** close the iFit app, wake the treadmill, and wait 30 seconds. Windows can hold on to
  an old connection if the bridge was killed instead of stopped.
- **No message when the game loads:** look in `ScriptHookV.log` and `ScriptHookVDotNet.log` in the game folder.

## Without the mod

`--mode keys` and `--mode pad` move the character with simulated input instead. They came first and are only a
fallback. `keys` can swap walking and jogging after a start; tap `Shift` once to fix it. `pad` needs the ViGEmBus
driver, which `uv sync` deliberately does not install:

```powershell
msiexec /i (Resolve-Path .venv\Lib\site-packages\vgamepad\win\vigem\install\x64\ViGEmBusSetup_x64.msi)
```

## Tests

```powershell
cd bridge; uv run pytest; cd ..
dotnet test tests\GTRunV.Core.Tests
```
