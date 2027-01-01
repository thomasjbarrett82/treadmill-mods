# The bridge

Reads the treadmill over Bluetooth and passes its speed on to the game mods. It is one program for every game.

## Setup

For a game, follow the Setup of its [mod](../README.md) instead: its installer brings the bridge too, and puts it in
`%LOCALAPPDATA%\Treadmill Bridge`, where all mods share it. To use the bridge by itself, you need Windows 10 version
2004 or later, Bluetooth, and the .NET 10 SDK or later.

1. Turn the treadmill on and close the iFit app.
2. Open PowerShell in this folder and find the treadmill's address:

   ```powershell
   .\start.ps1 --scan
   ```
3. If there is no `config.local.toml` yet, make one: `Copy-Item config.example.toml config.local.toml`
4. Open it in a text editor and set `address`.

## Run

```powershell
.\start.ps1          # add --sim to try it without the treadmill, or --log to record speed changes
```

The mods start the bridge by themselves, so you only need this for other uses.

Close the iFit app first, and wait for `[connected]`. **End** (in any window) or Ctrl+C stops it. Do not close its window
while the treadmill is tilted: the incline would stay where it is.

`--sim` speeds up to 9 mph over 30 seconds, slows down, pauses, walks, loses its signal, and repeats.

To get a program that runs without the .NET SDK, put `config.local.toml` beside the result of:

```powershell
dotnet publish src\Treadmill.Bridge -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Incline control

**This moves the treadmill.** In `config.local.toml`, under `[incline]`, set `enabled = true` and your
`activation_code`. Or let the bridge do both, with the belt stopped and no other bridge running:

```powershell
.\start.ps1 --find-code     # tries the known codes, saves the one that works, and allows incline control
```

Validated with a real treadmill. Try yours with a low `max_pct` first, as others may behave differently.

Keep the code secret. Incline control also has to be turned on in the mod. The bridge can set the incline and nothing
else.

## Activities

The bridge records walks as FIT and TCX files, in the folder the mod gives it (`--activities`) or else in
`Documents\Treadmill Activities`. **Files older than 30 days are deleted** when it starts, unless renamed.

## Troubleshooting

- **No signal:** close the iFit app, wake the treadmill, and wait 30 seconds. Windows can hold on to an old connection if
  the bridge was killed instead of stopped.
- **The port is in use:** another bridge is running.

## Code

| Project | |
|---|---|
| `src/Treadmill.Bridge` | The bridge: settings, smoothing, incline control, recording, the connection to the mods |
| `src/Shared` | Changes the config file. Also compiled into the C# mods |
| `src/IFit.Core` | iFit's protocol and Windows Bluetooth |
| `src/IFit.Cli` | The `ifit` tool: scan, activate, info, monitor, relay. See [IFIT.md](IFIT.md) |

```powershell
dotnet test Bridge.slnx
```
