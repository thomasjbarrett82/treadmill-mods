# The bridge

Reads the treadmill over Bluetooth and passes its speed on to the game mods. It is one program for every game.

## Setup

You need Windows 10 version 2004 or later, Bluetooth, and the .NET 10 SDK or later.

```powershell
dotnet run --project src\IFit.Cli -- scan           # shows the treadmill's address
Copy-Item config.example.toml config.local.toml     # then set the address in it
```

## Run

```powershell
.\start.ps1          # add --sim to try it without the treadmill, or --log to record speed changes
```

The GTA mods start the bridge by themselves, so you only need this for other uses.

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
