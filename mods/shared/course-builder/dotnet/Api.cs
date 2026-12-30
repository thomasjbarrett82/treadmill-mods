using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CourseBuilder;

public sealed record Request(string Method, string Path, string Host, string Token, string Body = "");
public sealed record Answer(int Status, string Type, byte[] Body)
{
    public string Text => Encoding.UTF8.GetString(Body);
}

/// Everything that the page asks for: the same as Api.cpp, so keep the two in step. May be called from several threads.
/// token: the page must send this, which other web sites do not know. host: as the browser calls this server, such as 127.0.0.1:1234.
/// Other names may be another web site's trick. web: the files of the page, by name.
public sealed class Api(Game game, Settings settings, Library library, string token, string host, Func<string, string?> web)
{
    const int Overview = 4096, Close = 1024; // points of the whole map's picture, and of a tile

    /// An answer that is not the usual one.
    sealed class Problem(int status, string text) : Exception(text)
    {
        public int Status => status;
    }

    readonly Lock saving = new();
    readonly Lazy<Task<World>> loading = new(() => Task.Run(game.Load));
    readonly Dictionary<(Vec, Vec, bool), Leg> legs = [];
    byte[]? overview;

    /// The world, if it is ready.
    World Ready(string? id = null)
    {
        if (id != null && id != game.WorldId) throw new Problem(404, "There is no such world.");
        return loading.Value.IsCompletedSuccessfully ? loading.Value.Result : throw new Problem(409, "The map is not ready.");
    }

    static JsonArray Show(Vec p) => [Math.Round(p.X, 2), Math.Round(p.Y, 2), Math.Round(p.Z, 2)];

    JsonObject Show(Draft c) => new()
    {
        ["name"] = c.Name, ["description"] = c.Description, ["world"] = game.WorldId, ["start"] = Show(c.Start),
        ["points"] = new JsonArray([.. c.Points.Select(p => new JsonObject { ["at"] = Show(p.At), ["routed"] = p.Routed, ["range"] = p.Range })]),
    };

    static Vec Point(JsonNode? j)
    {
        if (j is not JsonArray { Count: 3 } a) throw new Problem(400, "A position has three numbers.");
        var p = new Vec(Number(a[0]), Number(a[1]), Number(a[2]));
        return Math.Abs(p.X) < 20000 && Math.Abs(p.Y) < 20000 && Math.Abs(p.Z) < 5000 ? p : throw new Problem(400, "That is outside of the map.");
    }

    static double Number(JsonNode? j) => (j ?? throw new JsonException()).GetValue<double>();
    static double Number(JsonNode? j, double usual) => j?.GetValue<double>() ?? usual;

    Draft ReadCourse(JsonNode? j)
    {
        if (j is not JsonObject) throw new JsonException();
        if ((string?)j["world"] != game.WorldId) throw new Problem(404, "There is no such world.");
        if (j["points"] is not JsonArray points) throw new JsonException();
        if (points.Count > 1000) throw new Problem(400, "A course can have at most 1000 waypoints.");
        return new(((string?)j["name"] ?? "").Trim(), ((string?)j["description"] ?? "").Trim(), Point(j["start"]),
            [.. points.Select(p => new Stop(Point(p?["at"]), (bool?)p!["routed"] ?? true, Number(p["range"], 20)))]);
    }

    JsonObject Plan(JsonNode asked)
    {
        var course = ReadCourse(asked);
        var world = Ready();
        bool direct = (bool?)asked["direct"] ?? false;
        var shown = new JsonArray();
        var line = new List<Vec> { course.Start };
        var from = course.Start;
        foreach (var stop in course.Points)
        {
            var key = (from, stop.At, stop.Routed && !direct);
            Leg? leg;
            lock (legs) legs.TryGetValue(key, out leg);
            leg ??= Leg.Find(world, from, stop.At, key.Item3);
            lock (legs)
            {
                if (legs.Count > 3000) legs.Clear();
                legs[key] = leg;
            }
            shown.Add(new JsonObject { ["line"] = new JsonArray([.. leg.Line.Select(Show)]), ["metres"] = leg.Metres, ["problem"] = leg.Problem, ["warning"] = leg.Warning });
            line.AddRange(leg.Line);
            from = stop.At;
        }
        var profile = Profile.Of(line);
        // On the belt it is less far than in the game, when running is faster there.
        double mph = Math.Clamp(Number(asked["mph"], 3), 0.5, 15), seconds = profile.Metres / game.Mps(mph, settings.Ini);
        return new()
        {
            ["legs"] = shown, ["metres"] = profile.Metres, ["climb"] = profile.Climb, ["descent"] = profile.Descent, ["steepest"] = profile.Steepest,
            ["profile"] = new JsonArray([.. profile.Points.Select(p => new JsonArray(p.Metres, p.At.X, p.At.Y, p.At.Z))]),
            ["seconds"] = seconds, ["beltMetres"] = seconds * mph / PaceSelector.MphPerMps,
        };
    }

    JsonObject Ask(Request request, string what)
    {
        bool get = request.Method == "GET";
        if (get && what == "start")
            return new()
            {
                ["title"] = game.Title, ["worlds"] = new JsonArray(new JsonObject { ["id"] = game.WorldId, ["name"] = game.WorldName }), ["worldWord"] = "Map", ["signWord"] = "Place",
                ["usual"] = "Roads", ["way"] = "road", ["levels"] = true, ["imperial"] = settings.Imperial, ["direct"] = settings.Direct,
            };
        if (get && (what.StartsWith("world/") || what.StartsWith("tours/")))
        {
            if (what[6..] != game.WorldId) throw new Problem(404, "There is no such world.");
            if (!loading.Value.IsCompleted) return new() { ["state"] = "loading" };
            if (!loading.Value.IsCompletedSuccessfully) return new() { ["state"] = "failed" };
            var world = Ready();
            if (what[0] == 't') return new() { ["state"] = "ready", ["courses"] = new JsonArray([.. library.Theirs().Select(Show)]) };
            return new()
            {
                ["state"] = "ready", ["reach"] = world.Reach, ["tiles"] = world.Tiles, ["finest"] = world.Reach * 2 / Overview,
                ["places"] = new JsonArray([.. world.Signs.Where(s => Math.Max(Math.Abs(s.At.X), Math.Abs(s.At.Y)) <= world.Reach) // one in GTBikeV's list is far off
                    .Select(s => new JsonObject { ["name"] = s.Name, ["at"] = Show(s.At) })]),
                ["looks"] = new JsonArray(new JsonObject { ["id"] = "map", ["name"] = "Map" }),
            };
        }
        if (get && what == "courses")
            return new() { ["courses"] = new JsonArray([.. library.List().Select(c => new JsonObject { ["id"] = c.Id, ["course"] = Show(c.Course) })]) };
        if (request.Method != "POST") throw new Problem(404, "There is no such thing.");

        var asked = JsonNode.Parse(request.Body) as JsonObject ?? throw new JsonException();
        Vec? from = asked["from"] is { } f ? Point(f) : null;
        switch (what)
        {
            case "plan": return Plan(asked);
            case "snap":
            {
                var world = Ready((string?)asked["world"] ?? "");
                double x = Number(asked["x"]), y = Number(asked["y"]);
                if (!(Math.Abs(x) <= world.Reach && Math.Abs(y) <= world.Reach)) throw new Problem(400, "That is outside of the map.");
                return world.Streets.Snap(x, y, (bool?)asked["exact"] ?? false, from, (double?)asked["height"]) is { } snapped
                    ? new() { ["at"] = Show(snapped.At), ["connected"] = snapped.Connected } : new() { ["at"] = null };
            }
            case "levels":
                return new() { ["levels"] = new JsonArray([.. Ready((string?)asked["world"] ?? "").Streets.Levels(Point(asked["at"]), from).Select(Show)]) };
            case "save":
                lock (saving)
                {
                    string id = (string?)asked["id"] ?? "";
                    if (library.Save(ref id, ReadCourse(asked["course"])) is { Length: > 0 } problem) throw new Problem(422, problem);
                    return new() { ["id"] = id };
                }
            case "delete":
                lock (saving) return library.Delete((string?)asked["id"] ?? "") is { Length: > 0 } wrong ? throw new Problem(422, wrong) : new();
            default: throw new Problem(404, "There is no such thing.");
        }
    }

    /// Such as picture/map/liberty_city and tile/map/liberty_city/12/3: from the west and from the south.
    byte[] Draw(string[] parts)
    {
        if (parts.Length < 3 || parts[1] != "map") throw new Problem(404, "There is no such picture.");
        var world = Ready(parts[2]);
        double side = world.Reach * 2 / world.Tiles;
        if (parts is ["picture", _, _]) return overview ??= world.Picture.Draw(-world.Reach, -world.Reach, world.Reach * 2, Overview);
        if (parts is ["tile", _, _, var a, var b] && int.TryParse(a, out int x) && int.TryParse(b, out int y) && x >= 0 && y >= 0 && x < world.Tiles && y < world.Tiles)
            return world.Picture.Draw(x * side - world.Reach, y * side - world.Reach, side, Close);
        throw new Problem(404, "There is no such picture.");
    }

    public Answer Handle(Request request)
    {
        static Answer Json(int status, JsonObject json) => new(status, "application/json", Encoding.UTF8.GetBytes(json.ToJsonString()));
        static Answer Refuse(int status, string text) => Json(status, new() { ["problem"] = text });
        if (request.Host != host) return Refuse(403, "Wrong host.");
        if (!request.Path.StartsWith("/api/", StringComparison.Ordinal))
        {
            string name = request.Path == "/" ? "index.html" : request.Path[1..];
            if (request.Method != "GET" || web(name) is not { } text) return Refuse(404, "There is no such page.");
            if (name == "index.html") text = text.Replace("{{token}}", token).Replace("{{title}}", game.Title);
            return new(200, (name.EndsWith(".js") ? "text/javascript" : name.EndsWith(".css") ? "text/css" : "text/html") + "; charset=utf-8", Encoding.UTF8.GetBytes(text));
        }
        if (token == "" || request.Token != token) return Refuse(403, "Open the course builder again: this page is from an earlier time.");
        string what = request.Path[5..];
        try
        {
            if (request.Method == "GET" && (what.StartsWith("picture/") || what.StartsWith("tile/"))) return new(200, "image/png", Draw(what.Split('/')));
            return Json(200, Ask(request, what));
        }
        catch (Problem p) { return Refuse(p.Status, p.Message); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException) { return Refuse(400, "That request makes no sense."); }
    }
}
