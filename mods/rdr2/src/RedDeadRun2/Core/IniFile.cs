using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace RedDeadRun2.Core;

/// A small INI reader and writer. Bad values fall back to the default and are reported.
public sealed class IniFile
{
    readonly Dictionary<string, string> values = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Problems { get; } = new();

    public static IniFile Parse(string text)
    {
        var ini = new IniFile();
        string section = "";
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[' && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2).Trim(); continue; }
            int equals = line.IndexOf('=');
            if (equals > 0) ini.values[section + "." + line.Substring(0, equals).Trim()] = line.Substring(equals + 1).Trim();
        }
        return ini;
    }

    public string Text(string key, string fallback) => values.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;

    public bool Flag(string key, bool fallback) => Read(key, fallback, (string s, out bool v) => bool.TryParse(s, out v));

    public int Whole(string key, int fallback, int min, int max) => Read(key, fallback, (string s, out int v) =>
        int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) && v >= min && v <= max);

    public double Number(string key, double fallback, double min, double max) => Read(key, fallback, (string s, out double v) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= min && v <= max);

    public T Choice<T>(string key, T fallback) where T : struct, Enum => Read(key, fallback, (string s, out T v) =>
        Enum.TryParse(s, true, out v) && Enum.IsDefined(typeof(T), v));

    delegate bool Reader<T>(string text, out T value);

    T Read<T>(string key, T fallback, Reader<T> read)
    {
        if (!values.TryGetValue(key, out var text) || text.Length == 0) return fallback;
        if (read(text, out T value)) return value;
        Problems.Add($"{key}={text}");
        return fallback;
    }

    /// Writes through a temporary file, so a crash cannot leave half a file behind.
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
