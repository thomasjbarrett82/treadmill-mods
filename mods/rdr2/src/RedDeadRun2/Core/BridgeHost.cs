using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RedDeadRun2.Core;

/// How to run the bridge. Read again each time it starts.
public sealed class BridgeLaunch
{
    public string Program = "", Config = "", Output = "", Activities = "";
    public int Port;
    public bool Simulate, Log;

    public string Arguments(int gameId, bool findCode) =>
        $"--port {Port} --game {gameId} --output \"{Output}\"" + (File.Exists(Config) ? $" --config \"{Config}\"" : "") +
        (findCode ? " --find-code" : (Activities != "" ? $" --activities \"{Activities}\"" : "") + (Simulate ? " --sim" : "") + (Log ? " --log" : ""));
}

/// Starts and stops the bridge, on its own thread. It asks the bridge to stop and never kills it, because only the
/// bridge can put the treadmill's incline back. The bridge also stops by itself when the game is gone.
public sealed class BridgeHost : IDisposable
{
    enum Ask { None, Start, Stop, Restart, FindCode }

    const int StillRaised = 4; // the bridge's exit code
    const int StepMs = 200, GoneMs = 45000; // the bridge may take 30 s to let go of the treadmill

    readonly Func<BridgeLaunch> launch;
    readonly Func<bool> connected;
    readonly int port, gameId = Process.GetCurrentProcess().Id;
    readonly ManualResetEvent quit = new(false);
    readonly object gate = new();
    Ask asked;
    volatile Process? process; // the one we started, if any
    volatile string status = "";
    volatile int searches;
    readonly ConcurrentQueue<string> notices = new();

    /// connected: whether the mod is talking to a bridge now.
    public BridgeHost(int port, Func<BridgeLaunch> launch, Func<bool> connected)
    {
        (this.port, this.launch, this.connected) = (port, launch, connected);
        new Thread(Run) { IsBackground = true, Name = "RedDeadRun2 bridge host" }.Start();
    }

    /// What is going on, for when the mod is not connected to the bridge.
    public string Status => status == "" ? "Bridge not running" : status;

    /// Whether the mod is connected to a bridge, or the one it started is still going.
    public bool Running => connected() || process != null;

    /// Does nothing if a bridge is already running, whoever started it.
    public void Start()
    {
        lock (gate) asked = asked switch { Ask.Stop or Ask.Restart => Ask.Restart, Ask.FindCode => Ask.FindCode, _ => Ask.Start }; // so as not to forget the stop
    }

    public void Stop() { lock (gate) asked = Ask.Stop; }
    public void Restart() { lock (gate) asked = Ask.Restart; }

    /// Stops the bridge, lets it find the treadmill's activation code and save it in its config, and starts it again.
    public void FindCode() { lock (gate) asked = Ask.FindCode; }

    /// How many searches for the code have ended: the config may have changed.
    public int Searches => searches;

    /// The next thing to tell the player, once. Null if there is nothing.
    public string? TakeNotice() => notices.TryDequeue(out var text) ? text : null;

    void Run()
    {
        while (!quit.WaitOne(StepMs))
        {
            try
            {
                Ask ask;
                lock (gate) (ask, asked) = (asked, Ask.None);
                if (ask == Ask.Stop) { if (StopRunning() && !status.StartsWith(ProblemMark)) status = "Bridge stopped"; }
                else if (ask == Ask.Restart) { if (StopRunning()) Launch(); }
                else if (ask == Ask.FindCode) Search();
                else if (ask == Ask.Start && !AlreadyRunning()) Launch();
                Watch();
            }
            catch (Exception e)
            {
                // An exception that escapes a background thread takes the whole game down.
                status = "Bridge problem: " + e.Message;
            }
        }
    }

    /// Waits for one that is on its way out.
    bool AlreadyRunning()
    {
        AwaitStart();
        if (!connected() && Exists()) status = "Waiting for the bridge";
        WaitFor(() => connected() || !Exists());
        if (connected()) status = ""; // nothing to report
        return connected() || Exists();
    }

    /// The one we launched counts as running, but cannot be found or stopped until it is ready.
    void AwaitStart()
    {
        if (process is { HasExited: false } starting) WaitFor(() => Exists() || connected() || starting.HasExited);
    }

    void Search()
    {
        if (!StopRunning())
        {
            notices.Enqueue(status);
            return;
        }
        Launch(findCode: true);
        while (process is { HasExited: false })
        {
            if (LastLine(launch().Output, "") is { } line) status = line; // "Trying activation code 3 of 45"
            lock (gate)
                if (asked is Ask.Stop or Ask.Restart) Signal(); // carried out afterwards
            if (quit.WaitOne(StepMs)) { Signal(); return; }
        }
        if (process == null)
        {
            notices.Enqueue(status);
            return;
        }
        bool found = process.ExitCode == 0, cancelled = process.ExitCode == 3;
        notices.Enqueue(found ? "Activation code found and saved. The bridge now allows incline control."
            : "No activation code: " + (LastLine(launch().Output, ErrorMark) ?? "the bridge failed"));
        process.Dispose();
        process = null;
        searches++;
        bool stop;
        lock (gate) stop = asked == Ask.Stop;
        if (cancelled) status = "Bridge stopped";
        else if (!stop) Launch();
    }

    void Launch(bool findCode = false)
    {
        var how = launch();
        if (!File.Exists(how.Program))
        {
            status = "Bridge not found: install the mod again";
            return;
        }
        status = "Starting the bridge";
        Directory.CreateDirectory(Path.GetDirectoryName(how.Output)!);
        process?.Dispose();
        process = null;
        process = StartWithoutWindow(how.Program, how.Arguments(gameId, findCode));
    }

    /// Without a window, not just with a hidden one: we start before the game has its own, and the bridge's could keep the focus from it.
    /// Process.Start can do that too, but then the bridge inherits the game's open files and connections.
    static Process StartWithoutWindow(string program, string arguments)
    {
        var info = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)), Flags = ForceOffFeedback };
        if (!CreateProcessW(program, new StringBuilder($"\"{program}\" {arguments}"), IntPtr.Zero, IntPtr.Zero, false, CreateNoWindow, IntPtr.Zero,
            Path.GetDirectoryName(program), ref info, out var started)) throw new Win32Exception();
        try
        {
            var found = Process.GetProcessById(started.ProcessId);
            _ = found.Handle; // keeps it open, or the exit code is lost when the bridge ends
            return found;
        }
        finally
        {
            CloseHandle(started.Thread);
            CloseHandle(started.Process);
        }
    }

    const int ForceOffFeedback = 0x80, CreateNoWindow = 0x08000000;

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharsWide, CharsHigh, Fill, Flags;
        public short Show, ReservedSize;
        public IntPtr ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcessW(string program, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, int flags,
        IntPtr environment, string? folder, ref StartupInfo info, out ProcessInformation started);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    /// Notices when the one we started ends, and why.
    void Watch()
    {
        if (process is not { HasExited: true } ended) return;
        status = ended.ExitCode == 0 ? "Bridge stopped" : ProblemMark + (LastLine(launch().Output, ErrorMark) ?? $"stopped with code {ended.ExitCode}");
        if (ended.ExitCode == StillRaised) notices.Enqueue(status);
        ended.Dispose();
        process = null;
    }

    const string ErrorMark = "Error: ", ProblemMark = "Bridge: ";

    /// The last line of the bridge's messages that begins like this, without the beginning.
    static string? LastLine(string file, string mark)
    {
        try
        {
            using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return reader.ReadToEnd().Split('\n').LastOrDefault(l => l.Trim() != "" && l.StartsWith(mark))?.Substring(mark.Length).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// Returns true once no bridge is running.
    bool StopRunning()
    {
        AwaitStart();
        if (!Exists())
        {
            if (!connected()) return true;
            status = "Close the bridge's window first: it is an older version";
            return false;
        }
        status = "Stopping the bridge";
        Signal();
        if (WaitFor(() => !Exists()))
        {
            if (process is { } ours && ours.WaitForExit(5000)) Watch(); // in case it has something to say
            return true;
        }
        status = "The bridge does not stop";
        return false;
    }

    bool WaitFor(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
            if (clock.ElapsedMilliseconds > GoneMs || quit.WaitOne(StepMs)) return false;
        return true;
    }

    /// The bridge holds this event for as long as it runs, and stops when it is set.
    string EventName => $@"Local\TreadmillBridge.Stop.{port}";

    bool Exists()
    {
        if (!EventWaitHandle.TryOpenExisting(EventName, out var handle)) return false;
        handle.Dispose();
        return true;
    }

    void Signal()
    {
        if (!EventWaitHandle.TryOpenExisting(EventName, out var handle)) return;
        using (handle) handle.Set();
    }

    /// Asks it to stop, without waiting. For when the mod itself is going away.
    public void StopNow()
    {
        try { Signal(); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { }
    }

    /// Leaves the bridge running.
    public void Dispose() => quit.Set();
}
