# GTRunV (working name)

Walk or run on an iFit treadmill to move your character in **GTA V Enhanced, Story Mode**.
See [PLAN.md](PLAN.md) for the roadmap.

**Status: Phase 1.** A Python bridge reads the treadmill over Bluetooth and moves the left stick of a virtual
Xbox controller. You steer with the mouse or a second person does. It is not a game mod yet.

> **Never use this in GTA Online.** It needs BattlEye off, and simulated input can get you banned.

## Safety

- The bridge only reads from the treadmill. It connects without the activation code, so it cannot start,
  stop or change the speed of the belt. **Use the treadmill's own controls, and wear the safety key.**
- Stopping the bridge stops the avatar, **not the belt**.
- If readings stop for 2 seconds, all input is released.

## Setup

You need Windows, Bluetooth, [uv](https://docs.astral.sh/uv/) and the `ifit` project in `../ifit-main`.

```powershell
cd bridge
uv sync
Copy-Item config.example.toml config.local.toml   # then set your treadmill's address
```

`uv run ifit scan` shows the address.

### Controller driver

`--mode pad` needs the ViGEmBus driver. `uv sync` deliberately does not install it, but the signed installer
comes with the `vgamepad` package. It asks for administrator rights:

```powershell
msiexec /i (Resolve-Path .venv\Lib\site-packages\vgamepad\win\vigem\install\x64\ViGEmBusSetup_x64.msi)
```

Without it, use `--mode keys`, which has three paces: jog (`W`), walk up to 4.0 mph (one tap of
`Shift`, since the game starts every move at a jog) and sprint from 8 mph (hold `Shift`).

## Try it without the treadmill

```powershell
uv run python -m gtrun_bridge --sim --dry-run      # shows speeds, sends nothing
uv run python -m gtrun_bridge --sim --delay 10     # moves the avatar; switch to the game within 10 s
```

The simulation speeds up to 9 mph over 30 seconds, slows down, pauses, walks, loses its signal, and repeats.

## Play

1. Turn BattlEye off: in the Rockstar launcher's settings, or with the Steam launch option `-nobattleye`.
2. Close the iFit app, which can hold the treadmill's Bluetooth connection.
3. Start Story Mode and stand somewhere open and safe.
4. Run `uv run python -m gtrun_bridge` and wait for `[connected]`.
5. Switch to the game, then start the belt from the treadmill console at a slow walk.

Press **End** anywhere to release all input and quit.

**`--mode keys` only:** use borderless windowed mode and keep the game focused, because keys go to whichever
window is active. If the game runs as administrator, run the bridge as administrator too.

## Tuning

Edit `config.local.toml`. `pad.stick` maps belt speed to stick push and is the main setting for feel. The
defaults are guesses until they have been tried in the game.

## Troubleshooting

- **`NO SIGNAL` and `[reconnecting]`:** close the iFit app, wake the treadmill, and wait 30 seconds. Windows can
  hold on to an old connection if the bridge was killed instead of stopped.
- **The avatar ignores the bridge:** try `--sim --delay 10`. Unplug other controllers, since the game may be
  listening to one of those.
- **It jogs when you walk, and walks when you jog (`--mode keys`):** tap `Shift` once yourself, or pause the
  belt for a moment. The game toggles between the two and starts every move at a jog; the bridge counts from there.
- **End does nothing:** the game may be running as administrator. Press Ctrl+C in the bridge's window.

## Tests

```powershell
uv run pytest
```
