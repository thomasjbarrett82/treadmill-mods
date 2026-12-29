using System.Text.Json;

namespace Treadmill.Bridge;

/// Understands what the games send. See protocol/README.md. Everything not listed here is refused, and nothing
/// here can start or stop the belt or set its speed.
static class GameMessage
{
    const double MostMetres = 1e6;

    /// Carries out one line. Throws FormatException if it is not exactly as it should be.
    public static void Handle(ReadOnlyMemory<byte> line, GameSession session)
    {
        try
        {
            using var json = JsonDocument.Parse(line);
            Handle(new Fields(json.RootElement), session);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { throw new FormatException(e.Message); }
    }

    static void Handle(Fields m, GameSession session)
    {
        switch (m.Text("cmd"))
        {
            case "begin_session":
                string id = m.Text("id");
                if (id.Length is 0 or > 64) throw new FormatException("bad id");
                var (record, lat, lon) = (m.Flag("record"), m.Number("origin_lat", -80, 80, GeoMap.DefaultLat), m.Number("origin_long", -179, 179, GeoMap.DefaultLong));
                m.Done();
                session.Begin(id, record, lat, lon);
                break;
            case "move":
                var (x, y, z) = (m.Number("x", -MostMetres, MostMetres), m.Number("y", -MostMetres, MostMetres), m.Number("z", -MostMetres, MostMetres));
                double? slope = m.NumberOrNull("slope_pct", -1000, 1000);
                m.Done();
                session.Move(x, y, z, slope);
                break;
            case "incline":
                var mode = m.Text("mode") switch { "off" => InclineMode.Off, "practice" => InclineMode.Practice, "on" => InclineMode.On, _ => throw new FormatException("bad mode") };
                var wish = new InclineWish(mode, m.Number("strength", 0, 2, 1), m.Number("min_pct", 0, 100, 0), m.Number("max_pct", 0, 100, 100));
                m.Done();
                session.SetIncline(wish);
                break;
            case "end_lap": m.Done(); session.EndLap(); break;
            case "discard_activity": m.Done(); session.Discard(); break;
            case "end_session": m.Done(); session.End(); break;
            default: throw new FormatException("unknown cmd");
        }
    }

    /// Keeps count of the fields used, so that unknown ones are refused too.
    sealed class Fields(JsonElement message)
    {
        int used;

        JsonElement? Get(string name)
        {
            if (!message.TryGetProperty(name, out var value)) return null;
            used++;
            return value;
        }

        JsonElement Need(string name) => Get(name) ?? throw new FormatException($"{name} is missing");

        public string Text(string name) => Need(name).GetString() ?? throw new FormatException($"{name} is null");
        public bool Flag(string name) => Need(name).GetBoolean();
        public double Number(string name, double min, double max) => Check(name, Need(name), min, max);
        public double Number(string name, double min, double max, double other) => Get(name) is { } value ? Check(name, value, min, max) : other;
        public double? NumberOrNull(string name, double min, double max) => Need(name) is { ValueKind: not JsonValueKind.Null } value ? Check(name, value, min, max) : null;

        static double Check(string name, JsonElement value, double min, double max) =>
            value.GetDouble() is var n && n >= min && n <= max ? n : throw new FormatException($"{name} is out of range");

        public void Done()
        {
            if (message.EnumerateObject().Count() != used) throw new FormatException("unknown or repeated fields");
        }
    }
}
