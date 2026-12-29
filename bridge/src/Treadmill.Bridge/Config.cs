using Tomlyn;
using Tomlyn.Model;

namespace Treadmill.Bridge;

sealed class ConfigException(string message) : Exception(message);

sealed record InclineConfig
{
    public bool Enabled { get; init; }
    public string ActivationCode { get; init; } = "";
    public double MinPct { get; init; }
    public double MaxPct { get; init; } = 10;
    public double ResetPct { get; init; }

    public override string ToString() => $"incline {(Enabled ? "on" : "off")}, {MinPct} to {MaxPct}%"; // never the code
}

/// Settings, read from a TOML file.
sealed record Config
{
    public const string FileName = "config.local.toml";

    public static readonly IReadOnlyDictionary<string, int> PanicKeys = new Dictionary<string, int>
    {
        ["end"] = 0x23, ["pause"] = 0x13, ["f8"] = 0x77, ["f9"] = 0x78, ["f10"] = 0x79, ["f12"] = 0x7B,
    };

    public string Address { get; init; } = "";
    public double EmaS { get; init; } = 1;
    public double StaleS { get; init; } = 2;
    public double ReadTimeoutS { get; init; } = 3;
    public string PanicKey { get; init; } = "end";
    public int Port { get; init; } = 47800;
    public InclineConfig Incline { get; init; } = new();

    /// The nearest config file in the program's folder or one above it, so that it is found both in the source tree and beside a published program.
    public static string? Find(string from)
    {
        for (var folder = new DirectoryInfo(from); folder != null; folder = folder.Parent)
            if (Path.Combine(folder.FullName, FileName) is var path && File.Exists(path)) return path;
        return null;
    }

    public static Config Load(string path) => Parse(File.ReadAllText(path));

    public static Config Parse(string text)
    {
        TomlTable table;
        // Without the parser's own message, which could quote the activation code.
        try { table = Toml.ToModel(text); }
        catch (TomlException e) { throw new ConfigException($"the config file is not valid TOML{(e.Diagnostics.Count > 0 ? $", line {e.Diagnostics[0].Span.Start.Line + 1}" : "")}"); }

        var root = new Section(table, "the config file");
        root.Ignore("pad", "keys"); // only the Python bridge simulates input
        var incline = root.Sub("incline");
        var defaults = new Config();
        var limits = new InclineConfig();
        var config = new Config
        {
            Address = root.Text("address", defaults.Address),
            EmaS = root.Number("ema_s", defaults.EmaS),
            StaleS = root.Number("stale_s", defaults.StaleS),
            ReadTimeoutS = root.Number("read_timeout_s", defaults.ReadTimeoutS),
            PanicKey = root.Text("panic_key", defaults.PanicKey),
            Port = root.Whole("port", defaults.Port),
            Incline = new InclineConfig
            {
                Enabled = incline.Flag("enabled", limits.Enabled),
                ActivationCode = incline.Text("activation_code", limits.ActivationCode),
                MinPct = incline.Number("min_pct", limits.MinPct),
                MaxPct = incline.Number("max_pct", limits.MaxPct),
                ResetPct = incline.Number("reset_pct", limits.ResetPct),
            },
        };
        root.RejectOthers();
        incline.RejectOthers();
        config.Check();
        return config;
    }

    void Check()
    {
        if (!PanicKeys.ContainsKey(PanicKey)) throw new ConfigException($"panic_key must be one of: {string.Join(", ", PanicKeys.Keys)}");
        if (EmaS < 0 || StaleS <= 0 || ReadTimeoutS <= 0) throw new ConfigException("ema_s must not be negative; stale_s and read_timeout_s must be above 0");
        if (Port is < 1 or > 65535) throw new ConfigException("port must be from 1 to 65535");
        var i = Incline;
        if (!(0 <= i.MinPct && i.MinPct <= i.ResetPct && i.ResetPct <= i.MaxPct && i.MaxPct <= 15))
            throw new ConfigException("incline limits must be: 0 <= min_pct <= reset_pct <= max_pct <= 15");
        if (i.Enabled && (i.ActivationCode.Length is 0 || i.ActivationCode.Length % 2 != 0 || !i.ActivationCode.All(char.IsAsciiHexDigit)))
            throw new ConfigException("incline.enabled needs incline.activation_code (from `ifit activate`)");
    }

    sealed class Section(TomlTable table, string name)
    {
        readonly HashSet<string> known = [];

        object? Get(string key)
        {
            known.Add(key);
            return table.TryGetValue(key, out var value) ? value : null;
        }

        ConfigException Wrong(string key, string kind) => new($"{key} in {name} must be {kind}");

        public string Text(string key, string other) => Get(key) switch { null => other, string s => s, _ => throw Wrong(key, "text in quotes") };
        public bool Flag(string key, bool other) => Get(key) switch { null => other, bool b => b, _ => throw Wrong(key, "true or false") };
        public double Number(string key, double other) => Get(key) switch
        {
            null => other, long n => n, double d when double.IsFinite(d) => d, _ => throw Wrong(key, "a number"),
        };
        public int Whole(string key, int other) => Get(key) switch
        {
            null => other, long n and >= int.MinValue and <= int.MaxValue => (int)n, _ => throw Wrong(key, "a whole number"),
        };
        public Section Sub(string key) => Get(key) switch { null => new([], $"[{key}]"), TomlTable t => new(t, $"[{key}]"), _ => throw Wrong(key, "a section") };
        public void Ignore(params string[] keys) => known.UnionWith(keys);

        public void RejectOthers()
        {
            var others = table.Keys.Except(known).Order().ToList();
            if (others.Count > 0) throw new ConfigException($"unknown setting in {name}: {string.Join(", ", others)}");
        }
    }
}
