using System.Diagnostics;

namespace Treadmill.Bridge;

/// Messages on the console and, with --log, in a file. Never shows the activation code.
static class Log
{
    static readonly object Gate = new();
    static StreamWriter? file;

    /// Hidden wherever it turns up: the iFit library reports what it sent when something goes wrong.
    public static string Secret { get; set; } = "";

    public static string Hide(string text) => Secret == "" ? text : text.Replace(Secret, "<hidden>", StringComparison.OrdinalIgnoreCase);

    public static void Warn(string text)
    {
        lock (Gate) Console.Error.WriteLine($"\nWARNING: {Hide(text)}");
        Event(text);
    }

    /// Only for the file.
    public static void Event(string text)
    {
        lock (Gate) file?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {Hide(text)}");
    }

    public static string OpenFile(string folder)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"events-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        file = new StreamWriter(path) { AutoFlush = true };
        return path;
    }

    /// Everything for the console goes to this file instead. For when a game started the bridge, without a window.
    public static void RedirectConsole(string path)
    {
        var writer = TextWriter.Synchronized(new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true });
        Console.SetOut(writer);
        Console.SetError(writer);
    }

    /// Shows the iFit library's own warnings too.
    public static void ListenToLibrary()
    {
        IFit.IFitTrace.Source.Listeners.Clear();
        IFit.IFitTrace.Source.Listeners.Add(new Listener());
    }

    sealed class Listener : TraceListener
    {
        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType type, int id, string? message) => Warn(message ?? "");
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { }
    }
}
