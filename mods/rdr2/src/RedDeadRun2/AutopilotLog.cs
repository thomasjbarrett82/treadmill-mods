using System;
using System.Diagnostics;
using System.IO;

namespace RedDeadRun2;

/// Notes where the autopilot is and wants to go every second, and each decision as it is made.
/// Each start of the mod begins a new file and keeps the previous one as autopilot.old.log.
public sealed class AutopilotLog
{
    readonly Stopwatch sinceSample = Stopwatch.StartNew();
    bool started;

    public void Sample(Func<string> state)
    {
        if (started && sinceSample.ElapsedMilliseconds < 1000) return;
        sinceSample.Restart();
        Write(state());
    }

    public void Event(string what) => Write("* " + what);

    void Write(string text)
    {
        string file = ModSettings.AutopilotLogFile;
        try
        {
            if (!started)
            {
                started = true;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (File.Exists(file))
                {
                    File.Copy(file, Path.ChangeExtension(file, ".old.log"), true);
                    File.Delete(file);
                }
            }
            File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.f} {text}\r\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
