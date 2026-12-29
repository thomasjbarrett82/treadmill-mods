using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Treadmill.Shared;

/// Compiled into both the bridge and the C# mods. Reads and changes the bridge's config file (simple TOML), keeping its comments and layout. It is read again for
/// every change, so edits made by hand are not lost. The bridge has to restart to notice a change.
public sealed class BridgeConfig
{
    public const string FileName = "config.local.toml";
    public const double HighestIncline = 15;
    public static readonly string[] StopKeys = { "end", "pause", "f8", "f9", "f10", "f12" };

    static readonly Regex Header = new(@"^\s*\[\s*([^\[\]]+?)\s*\]\s*(#.*)?$");
    static readonly Regex Entry = new(@"^(\s*([\w-]+)\s*=\s*)(""(?:[^""\\]|\\.)*""|'[^']*'|[^#]*?)(\s*(?:#.*)?)$");
    static readonly Regex AddressShape = new("^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$"), CodeShape = new("^([0-9A-Fa-f]{2})+$");

    readonly string path;

    public BridgeConfig(string path) => this.path = path;

    public string FilePath => path;

    /// The file the bridge itself would find: in its folder or the nearest one above. Beside the program if there is none yet.
    public static string PathFor(string program)
    {
        string start = Path.GetDirectoryName(Path.GetFullPath(program))!;
        for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
            if (Path.Combine(folder.FullName, FileName) is var path && File.Exists(path)) return path;
        return Path.Combine(start, FileName);
    }

    // The defaults are the bridge's own.
    public string Address { get => Text("address", ""); set => Write("address", Quote(value)); }
    public double Smoothing { get => Number("ema_s", 1); set => Write("ema_s", value); }
    public double SignalLostAfter { get => Number("stale_s", 2); set => Write("stale_s", value); }
    public double ReadTimeout { get => Number("read_timeout_s", 3); set => Write("read_timeout_s", value); }
    public string StopKey { get => Text("panic_key", "end"); set => Write("panic_key", Quote(value)); }
    public bool InclineEnabled { get => Get("incline.enabled") == "true"; set => Write("incline.enabled", value ? "true" : "false"); }
    public bool HasActivationCode => IsCode(Text("incline.activation_code", "")); // the code itself never leaves this class
    public double InclineMin => Number("incline.min_pct", 0);
    public double InclineMax => Number("incline.max_pct", 10);
    public double InclineReset => Number("incline.reset_pct", 0);

    public void SetActivationCode(string code) => Write("incline.activation_code", Quote(code));

    /// Changes any of the limits. The others give way, because the bridge refuses to start unless min <= reset <= max.
    public void SetIncline(double? min = null, double? max = null, double? reset = null)
    {
        double low = min ?? InclineMin, high = max ?? InclineMax, rest = reset ?? InclineReset;
        if (min != null) high = Math.Max(high, low);
        else if (max != null) low = Math.Min(low, high);
        if (reset != null) (low, high) = (Math.Min(low, rest), Math.Max(high, rest));
        else rest = Math.Min(Math.Max(rest, low), high);
        var lines = Lines();
        Put(lines, "incline.min_pct", Format(low));
        Put(lines, "incline.max_pct", Format(high));
        Put(lines, "incline.reset_pct", Format(rest));
        Save(lines);
    }

    public static bool IsAddress(string text) => AddressShape.IsMatch(text);
    public static bool IsCode(string text) => CodeShape.IsMatch(text);

    // --- the file ------------------------------------------------------------------------

    string Text(string key, string other) => Get(key) is { Length: >= 2 } v && v[0] is '"' or '\'' ? v.Substring(1, v.Length - 2) : other;
    double Number(string key, double other) =>
        double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : other;

    static string Quote(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    static string Format(double value) => value.ToString("0.0##", CultureInfo.InvariantCulture);

    string? Get(string key)
    {
        try
        {
            var lines = Lines();
            return Find(lines, key, out _) is >= 0 and var i ? Entry.Match(lines[i]).Groups[3].Value : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    void Write(string key, double value) => Write(key, Format(value));

    void Write(string key, string value)
    {
        var lines = Lines();
        Put(lines, key, value);
        Save(lines);
    }

    List<string> Lines() => File.Exists(path) ? File.ReadAllText(path).Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList() : new();

    /// Through a temporary file, so that a crash cannot leave half a file behind.
    void Save(List<string> lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, string.Join(Environment.NewLine, lines) + Environment.NewLine); // UTF-8, without a byte order mark
        try
        {
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch
        {
            File.Delete(temp); // it may hold the activation code
            throw;
        }
    }

    /// The key's line, or -1. insertAt: where it would go, or -1 if its section is missing.
    static int Find(List<string> lines, string key, out int insertAt)
    {
        int dot = key.LastIndexOf('.');
        string section = dot < 0 ? "" : key.Substring(0, dot), name = key.Substring(dot + 1), current = "";
        insertAt = section == "" ? 0 : -1;
        for (int i = 0; i < lines.Count; i++)
        {
            if (Header.Match(lines[i]) is { Success: true } header)
            {
                current = header.Groups[1].Value;
                if (current == section) insertAt = i + 1;
            }
            else if (current == section && Entry.Match(lines[i]) is { Success: true } entry)
            {
                if (entry.Groups[2].Value == name) return i;
                insertAt = i + 1;
            }
        }
        return -1;
    }

    static void Put(List<string> lines, string key, string value)
    {
        int at = Find(lines, key, out int insertAt);
        if (at >= 0)
        {
            var entry = Entry.Match(lines[at]);
            lines[at] = entry.Groups[1].Value + value + entry.Groups[4].Value;
            return;
        }
        int dot = key.LastIndexOf('.');
        if (insertAt < 0)
        {
            lines.Add("");
            lines.Add("[" + key.Substring(0, dot) + "]");
            insertAt = lines.Count;
        }
        lines.Insert(insertAt, key.Substring(dot + 1) + " = " + value);
    }
}
