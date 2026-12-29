# iFit BLE client and FTMS relay for .NET 10

The library that the [bridge](README.md) is built on, and its command-line tool.

A C# port of [ianchi/ifit](https://github.com/ianchi/ifit). It talks to iFit fitness equipment
over Bluetooth LE, and can expose it as a standard fitness machine (FTMS) for apps such as Zwift.

## Requirements

- Windows 10 version 2004 or later, with the .NET 10 runtime
- A Bluetooth LE adapter (the relay needs one that supports the peripheral role)
- To build: the .NET 10 SDK or later

## Build and test

```powershell
dotnet build Bridge.slnx -c Release
dotnet test Bridge.slnx
```

To get a single `ifit.exe` that also runs on PCs without .NET:

```powershell
dotnet publish src/IFit.Cli -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

## Usage

```powershell
ifit scan                                    # Find devices, with their address and BLE code
ifit activate AA:BB:CC:DD:EE:FF              # Find the activation code by trying the known ones
ifit info AA:BB:CC:DD:EE:FF -v               # Show equipment information
ifit get AA:BB:CC:DD:EE:FF Kph Incline       # Read values (--json for JSON)
ifit set AA:BB:CC:DD:EE:FF CODE Mode=2 Kph=4 # Write values
ifit monitor AA:BB:CC:DD:EE:FF               # Show live values
ifit relay AA:BB:CC:DD:EE:FF CODE            # Run the FTMS relay
```

Add `--debug` to log to the console and to the `logs` folder. The relay is advertised under the name of the PC.

From code:

```csharp
using (var client = new IFitBleClient("AA:BB:CC:DD:EE:FF", activationCode))
{
    await client.ConnectAsync();
    await client.SetSpeedAsync(5.1);
    var values = await client.ReadCurrentValuesAsync();
    await client.DisconnectAsync();
}
```

## Layout

| Project | |
|---|---|
| `src/IFit.Core` | The client, the FTMS relay, the scanner and the activation code interceptor |
| `src/IFit.Cli` | The `ifit` command-line tool |
| `tools/IFit.DevTools` | Tools for development |
| `tests/IFit.Tests` | Tests |

`IFit.Core/Bluetooth` uses the Windows Bluetooth APIs, behind the `IBleConnection` and `IGattServer` interfaces.
`tests/IFit.Tests/golden.json` holds recorded output of the original that the port must reproduce,
except for the target incline (see below).

## Differences from the original

- Scaled values are rounded, not truncated: the original sends 5.1 km/h as 5.09.
- The relay reports mode changes made on the equipment. The original means to, but never does, because
  it compares the mode with the wrong type.
- When an app sends "stop", the relay pauses the treadmill before setting it to idle, and only confirms once the
  treadmill has accepted. The original only sets it to idle, which a real treadmill refused while the belt was
  running, and reports success regardless.
- The relay reports a new target incline in percent, as the standard says. The original sends degrees.
- Writing a characteristic that the equipment does not support is an error. The original sends the value
  anyway, which shifts the ones after it.
- The list of supported commands no longer includes the checksum of the response as if it were a command.
- `monitor` accepts numeric ids, and `get --json` prints only JSON to the standard output.
- `discover-activation` only explains that it is not supported, as the original does on Windows. The message
  reassembly is ported (`ActivationCodeInterceptor`), but not the Linux and macOS advertising.

## Credits

Based on [ianchi/ifit](https://github.com/ianchi/ifit) by Adrian Panella ([MIT license](LICENSE-ifit.txt)), which builds on
[zwifit](https://github.com/dawsontoth/zwifit) and [qdomyos-zwift](https://github.com/cagnulein/qdomyos-zwift).
