using System;
using System.Globalization;
using System.IO;

namespace Treadmill.Bridge;

/// The folder of saved activities.
public static class ActivityFiles
{
    const string Stamp = "yyyy-MM-dd HH-mm-ss";
    public const int KeepDays = 30;

    /// Without an extension.
    public static string Name(DateTime start) => start.ToString(Stamp, CultureInfo.InvariantCulture);

    /// Deletes FIT and TCX files that are too old. The age comes from the name, which also means that
    /// files the user has renamed or put there are never touched. Returns how many were deleted.
    public static int Purge(string folder, DateTime now)
    {
        if (!Directory.Exists(folder)) return 0;
        int deleted = 0;
        foreach (string file in Directory.GetFiles(folder))
        {
            if (Path.GetExtension(file).ToLowerInvariant() is not (".fit" or ".tcx")) continue;
            if (!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)) continue;
            if ((now - start).TotalDays <= KeepDays) continue;
            try { File.Delete(file); deleted++; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // in use: next time
        }
        return deleted;
    }
}
