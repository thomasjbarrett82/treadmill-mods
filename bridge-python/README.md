# The Python bridge

The first version of the [bridge](../bridge/README.md), kept until the C# one has proved itself on real walks. Both speak
the same [protocol](../protocol/README.md) and use the same config file, so a mod works with either, one at a time.

You need [uv](https://docs.astral.sh/uv/) and the `ifit` project in `../../ifit-main`.

```powershell
uv sync
uv run python -m gtrun_bridge       # add --sim to try it without the treadmill
uv run pytest
```

If this folder has moved, run `uv sync --reinstall`.

## Without a mod

`--mode keys` and `--mode pad` move the character in GTA V with simulated input instead. The C# bridge does not have these. They came first and are only a
fallback. `keys` can swap walking and jogging after a start; tap `Shift` once to fix it. `pad` needs the ViGEmBus
driver, which `uv sync` deliberately does not install:

```powershell
msiexec /i (Resolve-Path .venv\Lib\site-packages\vgamepad\win\vigem\install\x64\ViGEmBusSetup_x64.msi)
```
