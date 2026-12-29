using System.Globalization;
using System.Runtime.InteropServices;
using Treadmill.Bridge;

const string Usage = """
    Reads an iFit treadmill and passes its speed on to the game mods.

    treadmill-bridge [--sim] [--log] [--config FILE]

      --sim          pretend speeds, without a treadmill
      --log          record speed and mode changes in the logs folder
      --config FILE  instead of the nearest config.local.toml
    """;

CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
bool sim = false, logging = false;
string? path = null;
for (int i = 0; i < args.Length; i++)
    switch (args[i])
    {
        case "--sim": sim = true; break;
        case "--log": logging = true; break;
        case "--config" when i + 1 < args.Length: path = args[++i]; break;
        case "-h" or "--help": Console.WriteLine(Usage); return 0;
        default: Console.Error.WriteLine($"Unknown option: {args[i]}\n\n{Usage}"); return 2;
    }

Clock clock = Clocks.Real;
Config config;
SpeedTracker tracker;
ISource source;
GameServer server;
try
{
    path ??= Config.Find(AppContext.BaseDirectory);
    config = path == null ? new Config() : Config.Load(path);
    if (!sim && config.Address == "") throw new ConfigException("no treadmill address: copy config.example.toml to config.local.toml");
    Log.Secret = config.Incline.ActivationCode;
    Log.ListenToLibrary();
    tracker = new SpeedTracker(config.EmaS, config.StaleS);
    source = sim ? new SimSource(OnSample, clock) : new TreadmillSource(MakeTreadmill, OnSample, clock, config.Incline.ResetPct);
    if (!sim) MakeTreadmill(); // reports a bad address now, not every 5 seconds
    server = new GameServer(config.Port, tracker, clock, sim || config.Incline.Enabled ? source : null, config.Incline);
}
catch (Exception e) when (e is ConfigException or IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Error: {Log.Hide(e.Message)}");
    return 1;
}

if (logging) Console.WriteLine($"Logging to {Log.OpenFile(Path.Combine(Path.GetDirectoryName(path) ?? ".", "logs"))}");
if (config.Incline.Enabled && !sim) Console.WriteLine($"INCLINE CONTROL IS ON: the game may tilt the treadmill from {config.Incline.MinPct}% to {config.Incline.MaxPct}%.");
Console.WriteLine($"Press {config.PanicKey.ToUpperInvariant()} (anywhere) or Ctrl+C (here) to stop.");

string? reason = null;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; reason = "Ctrl+C"; };
int key = Config.PanicKeys[config.PanicKey];
Pressed(key); // forget any earlier press
source.Start();
try
{
    double nextPrint = 0;
    while (Volatile.Read(ref reason) == null)
    {
        if (Pressed(key)) { reason = "panic key"; break; }
        double now = clock(), speed = tracker.Speed(now);
        server.Update(speed);
        if (now >= nextPrint)
        {
            nextPrint = now + 0.5;
            string state = tracker.IsStale(now) ? "NO SIGNAL" : speed > 0 ? "MOVE" : "IDLE";
            string age = tracker.Sample is { } s ? $"{now - s.T:0.0}s ago" : "none yet";
            string line = $"{state,-9}  {speed / 0.44704,4:0.0} mph  {(server.Clients > 0 ? "game connected" : "waiting for game"),-16}  reading: {age}  [{source.Status}]";
            Console.Write($"\r{line,-95}");
        }
        Thread.Sleep(50);
    }
}
finally
{
    server.Dispose();
    Console.WriteLine("\nDisconnecting...");
    await source.StopAsync();
}
Console.WriteLine($"Stopped ({reason}).");
return 0;

void OnSample(Sample sample)
{
    if (tracker.Sample is not { } last || (last.Kph, last.Mode) != (sample.Kph, sample.Mode)) Log.Event($"treadmill kph={sample.Kph} mode={sample.Mode}");
    tracker.Update(sample);
}

ITreadmill MakeTreadmill() => config.Incline.Enabled
    ? new InclineTreadmill(config.Address, config.ReadTimeoutS, config.Incline, clock)
    : new ReadOnlyTreadmill(config.Address, config.ReadTimeoutS, clock);

// High bit: down now. Low bit: pressed since the last call, so a quick tap still counts.
static bool Pressed(int key) => (GetAsyncKeyState(key) & 0x8001) != 0;

[DllImport("user32.dll")]
static extern short GetAsyncKeyState(int key);
