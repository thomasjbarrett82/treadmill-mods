using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using IFit;
using IFit.Client;
using Treadmill.Bridge;
using Treadmill.Shared;

const string Usage = """
    Reads an iFit treadmill and passes its speed on to the game mods.

    treadmill-bridge [--sim] [--log] [--config FILE] [--port N] [--activities FOLDER]
                     [--game PID] [--output FILE]
    treadmill-bridge --find-code [--config FILE]
    treadmill-bridge --scan

      --sim          pretend speeds, without a treadmill
      --log          record speed and mode changes in the logs folder
      --config FILE  instead of the nearest config.local.toml
      --port N       instead of the one in the config
      --activities FOLDER  where to save walks, instead of Documents\Treadmill Activities
      --find-code    find the treadmill's activation code, save it in the config, allow incline control there, and quit
      --scan         show the address, code and name of each iFit treadmill near, and quit

    For a game that starts the bridge by itself:
      --game PID     stop when this process ends
      --output FILE  write messages to this file, not to the console
    """;

CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
bool sim = false, logging = false, findCode = false;
string activities = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Treadmill Activities");
string? path = null, output = null;
int? port = null, gameId = null;
for (int i = 0; i < args.Length; i++)
    switch (args[i])
    {
        case "--sim": sim = true; break;
        case "--log": logging = true; break;
        case "--find-code": findCode = true; break;
        case "--activities" when i + 1 < args.Length: activities = args[++i]; break;
        case "--config" when i + 1 < args.Length: path = args[++i]; break;
        case "--port" when i + 1 < args.Length && int.TryParse(args[i + 1], out int n) && n is >= 1 and <= 65535: port = n; i++; break;
        case "--game" when i + 1 < args.Length && int.TryParse(args[i + 1], out int id): gameId = id; i++; break;
        case "--output" when i + 1 < args.Length: output = args[++i]; break;
        case "--scan": return await Scan.RunAsync(() => IFitScanner.FindAllAsync(), Console.Out, Console.Error);
        case "-h" or "--help": Console.WriteLine(Usage); return 0;
        default: Console.Error.WriteLine($"Unknown option: {args[i]}\n\n{Usage}"); return 2;
    }

Clock clock = Clocks.Real;
Config config;
SpeedTracker tracker;
GameSession session;
ISource source;
GameServer server;
Process? game = null;
EventWaitHandle stopRequest;
try
{
    if (output != null) Log.RedirectConsole(output);
    if (gameId is { } wanted)
    {
        game = Process.GetProcessById(wanted);
        _ = game.HasExited; // fails now if we may not watch it
    }
    path ??= Config.Find(AppContext.BaseDirectory);
    config = path == null ? new Config() : Config.Load(path);
    if (port is { } other) config = config with { Port = other };
    if (findCode) return await FindCodeAsync();
    if (!sim && config.Address == "") throw new ConfigException("no treadmill address in config.local.toml (`treadmill-bridge --scan` shows it)");
    Log.Secret = config.Incline.ActivationCode;
    Log.ListenToLibrary();
    tracker = new SpeedTracker(config.EmaS, config.StaleS);
    source = sim ? new SimSource(OnSample, clock) : new TreadmillSource(MakeTreadmill, OnSample, clock, config.Incline.ResetPct, () => new ReadOnlyTreadmill(config.Address, config.ReadTimeoutS, clock));
    if (!sim) MakeTreadmill(); // reports a bad address now, not every 5 seconds
    session = new GameSession(tracker, clock, activities, sim || config.Incline.Enabled ? source : null, config.Incline);
    server = new GameServer(config.Port, tracker, clock, session, () => source.Status);
    // Another program of the same user can set this to stop the bridge. It exists for as long as the bridge runs.
    stopRequest = new EventWaitHandle(false, EventResetMode.ManualReset, StopEvent(), out bool isNew);
    if (!isNew) stopRequest.Reset(); // if it is new, someone may already have set it
    session.Purge();
}
catch (Exception e) when (e is ConfigException or IOException or UnauthorizedAccessException or ArgumentException or Win32Exception or InvalidOperationException or IFitException)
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
bool lowered = false;
try
{
    double nextPrint = 0;
    while (Volatile.Read(ref reason) == null)
    {
        if (Asked(key, stopRequest) is { } asked) { reason = asked; break; }
        double now = clock(), speed = tracker.Speed(now);
        server.Update(speed);
        if (output == null && now >= nextPrint)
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
    lowered = await source.StopAsync();
}
Console.WriteLine($"Stopped ({reason}).");
GC.KeepAlive(stopRequest);
if (lowered) return 0;
Console.Error.WriteLine("Error: the treadmill may still be raised. Lower it on its console");
return 4;

void OnSample(Sample sample)
{
    if (tracker.Sample is not { } last || (last.Kph, last.Mode) != (sample.Kph, sample.Mode)) Log.Event($"treadmill kph={sample.Kph} mode={sample.Mode}");
    tracker.Update(sample);
}

ITreadmill MakeTreadmill() => config.Incline.Enabled
    ? new InclineTreadmill(config.Address, config.ReadTimeoutS, config.Incline, clock)
    : new ReadOnlyTreadmill(config.Address, config.ReadTimeoutS, clock);

string StopEvent() => $@"Local\TreadmillBridge.Stop.{config.Port}";

string? Asked(int key, EventWaitHandle stop) =>
    Pressed(key) ? "panic key" : stop.WaitOne(0) ? "asked by a game" : game is { HasExited: true } ? "the game has closed" : null;

async Task<int> FindCodeAsync()
{
    if (path == null || config.Address == "") throw new ConfigException("set the treadmill's address first (`treadmill-bridge --scan` shows it)");
    using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopEvent(), out bool alone);
    if (!alone) throw new ConfigException("another bridge is running; stop it first");
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
    Log.ListenToLibrary();
    int key = Config.PanicKeys[config.PanicKey];
    Pressed(key); // forget any earlier press
    var options = new IFitClientOptions { ResponseTimeout = TimeSpan.FromSeconds(config.ReadTimeoutS) };
    var search = CodeFinder.FindAsync(() => new IFitBleClient(config.Address, null, options), config.Incline.ActivationCode, Console.WriteLine, cancel.Token);
    while (!search.IsCompleted)
    {
        if (Asked(key, stop) != null) cancel.Cancel();
        await Task.Delay(50);
    }
    string code;
    try { code = await search; }
    catch (OperationCanceledException)
    {
        Console.Error.WriteLine("Error: stopped before a code was found");
        return 3;
    }
    var file = new BridgeConfig(path);
    file.SetActivationCode(code); // before allowing it: the bridge refuses to start without a code
    file.InclineEnabled = true;
    Console.WriteLine("Found the activation code and saved it. Incline control is now allowed.");
    return 0;
}

// High bit: down now. Low bit: pressed since the last call, so a quick tap still counts.
static bool Pressed(int key) => (GetAsyncKeyState(key) & 0x8001) != 0;

[DllImport("user32.dll")]
static extern short GetAsyncKeyState(int key);
