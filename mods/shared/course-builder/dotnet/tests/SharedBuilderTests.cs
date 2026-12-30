using System.Text.Json.Nodes;

namespace CourseBuilder.Tests;

/// A folder that is gone after the test.
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("course-builder-test-").FullName;
    public string this[string name] => System.IO.Path.Combine(Path, name);
    public void Dispose() => Directory.Delete(Path, true);
}

/// Two roads from west to east, 500 m apart and not linked. The south one climbs 5 m every 100 m. Another crosses above it, at x = 600.
public sealed class TestGame(string folder, bool broken = false) : Game
{
    public override string Title => "A test";
    public override string WorldId => "here";
    public override string WorldName => "Here";
    public override string Courses => folder;
    public override string SettingsFile => Path.Combine(folder, "settings.ini");
    public override string? Missing => null;
    public override double Mps(double beltMph, IniFile settings) => (beltMph > 4 ? 2 : 1) * beltMph / PaceSelector.MphPerMps;

    public static World Make()
    {
        var nodes = new List<RoadNode>();
        var links = new Dictionary<int, List<RoadNode>>();
        void Road(int id, int count, Func<int, (float X, float Y, float Z)> at, double cost = 1)
        {
            for (int i = 0; i < count; i++)
            {
                var (x, y, z) = at(i);
                nodes.Add(new RoadNode(id + i, x, y, z, cost, 4));
                links[id + i] = [];
                if (i == 0) continue;
                links[id + i].Add(nodes[^2]);
                links[id + i - 1].Add(nodes[^1]);
            }
        }
        Road(100, 11, i => (i * 100, 0, i * 5));
        Road(200, 11, i => (i * 100, 500, 0), cost: 5);
        Road(300, 5, i => (600, i * 100 - 200, 60));
        var streets = new Streets(nodes, n => links[n.Id]);
        return new()
        {
            Streets = streets, Picture = new(streets), Reach = 2000, Tiles = 4, Signs = [new Sign("Here", default), new Sign("Off the map", new(-1659993, 0, 0))],
            Nearest = (x, y, z) => nodes.MinBy(n => Math.Pow(n.X - x, 2) + Math.Pow(n.Y - y, 2) + (z is { } h ? Math.Pow(n.Z - h, 2) : 0)),
        };
    }

    public override World Load() => broken ? throw new InvalidDataException() : Make();
}

/// As the page asks.
public sealed class Page
{
    const string Host = "127.0.0.1:5";
    public Api Api { get; }

    public Page(TempFolder folder, bool broken = false)
    {
        var game = new TestGame(folder.Path, broken);
        Api = new(game, new Settings(game), new Library(folder.Path, [], _ => false), "secret", Host, name => name == "index.html" ? "<{{token}}> {{title}}" : null);
    }

    public Answer Ask(string what, JsonObject? body = null, string token = "secret", string host = Host) =>
        Api.Handle(new(body == null ? "GET" : "POST", "/api/" + what, host, token, body?.ToJsonString() ?? ""));

    public JsonNode Good(string what, JsonObject? body = null)
    {
        var answer = Ask(what, body);
        Assert.True(answer.Status == 200, answer.Text);
        return JsonNode.Parse(answer.Text)!;
    }

    public JsonNode Wait(string what)
    {
        for (int i = 0; ; i++)
        {
            var answer = Good(what);
            if ((string?)answer["state"] != "loading") return answer;
            Assert.True(i < 500, "It takes too long");
            Thread.Sleep(20);
        }
    }
}

/// What all course builders in C# share. Each mod's own test project includes these.
public class SharedBuilderTests
{
    static Draft Sample(string name = "Some walk") => new(name, "Past the \"old\" mill", new(1.25, -2, 3), [new(new(100.1, 0, 4)), new(new(200, 5, 6), false, 8)]);

    [Fact]
    public void Writes_courses_that_the_mod_can_read_and_keeps_what_others_wrote_in_them()
    {
        string text = Sample().Write("""{"Extra":[{"Name":"flag"}],"Name":"Old","WayPointConfig":{"Radius":3}}""");
        var j = JsonNode.Parse(text)!;
        Assert.Equal(("flag", 3, "False"), ((string?)j["Extra"]![0]!["Name"], (int)j["WayPointConfig"]!["Radius"]!, (string?)j["WayPointList"]![1]!["Routed"]));
        Assert.Contains("100.1,", text);
        var read = Course.Parse(text)!;
        Assert.Equal((Sample().Name, Sample().Description, 1.25f), (read.Name, read.Description, read.StartPoint.X));
        Assert.Equal([(true, 20f), (false, 8f)], read.WayPointList.Select(w => (w.Routed, (float)w.Range)));
        Assert.All(new[] { "rubbish", "[1]", "" }, old => Assert.NotNull(Course.Parse(Sample().Write(old))));
        Assert.Equal("", Course.Parse((Sample() with { Description = "" }).Write())!.Description);
    }

    [Fact]
    public void A_click_goes_to_the_nearest_road_that_can_be_walked_to()
    {
        var streets = TestGame.Make().Streets;
        var a = streets.Snap(203, 30, false, null, null)!.Value;
        Assert.True(a.Connected && a.At.Flat(new(203, 0, 0)) < 0.1 && Math.Abs(a.At.Z - 10.15) < 0.1);
        Assert.Null(streets.Snap(200, 250, false, null, null));
        Assert.False(streets.Snap(200, 510, false, a.At, null)!.Value.Connected);
        // On the road below it, as that is where the start is.
        Assert.InRange(streets.Snap(601, 1, false, a.At, null)!.Value.At.Z, 29, 31);
        Assert.Equal(new Vec(803, 2, 40.15), streets.Snap(803, 2, true, a.At, null)!.Value.At with { Z = 40.15 });
        Assert.Equal(60, streets.Snap(601, 1, false, null, 58)!.Value.At.Z, 1);
        Assert.Equal(30, streets.Snap(601, 1, false, null, 20)!.Value.At.Z, 1);
    }

    [Fact]
    public void Tells_roads_above_each_other_apart()
    {
        var streets = TestGame.Make().Streets;
        Assert.Equal([30.0, 60.0], streets.Levels(new(600, 0, 0), null).Select(l => Math.Round(l.Z)));
        Assert.Single(streets.Levels(new(600, 0, 0), new(0, 0, 0)));
        Assert.Empty(streets.Levels(new(200, 250, 0), null));
    }

    [Fact]
    public void Plans_a_course_and_measures_it()
    {
        var world = TestGame.Make();
        var leg = Leg.Find(world, new(0, 0, 0), new(1000, 0, 50), true);
        Assert.Equal(("", ""), (leg.Problem, leg.Warning));
        Assert.InRange(leg.Metres, 999, 1001);
        Assert.Equal((new Vec(0, 0, 0), new Vec(1000, 0, 50)), (leg.Line[0], leg.Line[^1]));
        // Never back and forth, and it stays on the road.
        Assert.All(leg.Line.Zip(leg.Line.Skip(1)), p => Assert.True(p.Second.X > p.First.X && p.Second.Y == 0));

        // Between two points of the road, and beside it.
        var part = Leg.Find(world, new(130, 0, 6.5), new(470, 10, 23.5), true);
        Assert.InRange(part.Metres, 339, 350);
        Assert.All(part.Line, p => Assert.InRange(p.X, 129, 471));
        Assert.Equal("", part.Warning);

        Assert.Contains("no road", Leg.Find(world, new(0, 0, 0), new(500, 500, 0), true).Warning);
        Assert.Contains("off the road", Leg.Find(world, new(0, 0, 0), new(150, -190, 5), true).Warning);
        Assert.Contains("highway", Leg.Find(world, new(0, 500, 0), new(1000, 500, 0), true).Warning);
        Assert.Equal("", Leg.Find(world, new(0, 500, 0), new(1000, 500, 0), false).Warning);

        var there = Profile.Of(leg.Line);
        Assert.InRange(there.Climb, 48, 51);
        Assert.InRange(there.Descent, 0, 0.1);
        Assert.InRange(there.Steepest, 4.9, 5.1);
        Assert.InRange(there.Points.Count, 100, Profile.MostPoints);
        var loop = Profile.Of([.. leg.Line, .. Leg.Find(world, new(1000, 0, 50), new(0, 0, 0), true).Line]);
        Assert.InRange(loop.Metres, 1998, 2002);
        Assert.InRange(loop.Climb - loop.Descent, -0.5, 0.5);
        Assert.Empty(Profile.Of([new(1, 1, 1)]).Points);
        Assert.Empty(Profile.Of([new(1, 1, 1), new(1, 1, 1)]).Points);
    }

    static Library Files(TempFolder folder, string mine, params string[] others) => new(folder[mine], others.Select(o => folder[o]), f => f == "7.json") { Remove = File.Delete };

    [Fact]
    public void Saves_changes_and_deletes_only_the_users_own_courses()
    {
        using var folder = new TempFolder();
        IniFile.Write(folder[@"theirs\x.json"], Sample("Taken").Write());
        IniFile.Write(folder["secret.json"], Sample("Secret").Write());
        var library = Files(folder, "mine", "theirs");
        Assert.Empty(library.List());

        string id = "";
        Assert.Equal("", library.Save(ref id, Sample(@"..\..\Café: a <walk>?")));
        Assert.Equal("Caf_a_walk.json", id);
        // Under another name it is still the same file.
        IniFile.Write(folder[@"mine\" + id], Sample("A").Write("""{"Extra":[1]}"""));
        Assert.Equal("", library.Save(ref id, Sample("Another")));
        Assert.Equal("Caf_a_walk.json", id);
        Assert.Contains("Extra", File.ReadAllText(folder[@"mine\" + id]));
        Assert.Equal("Another", Assert.Single(library.List()).Course.Name);
        string second = "";
        Assert.NotEqual("", library.Save(ref second, Sample("aNOTHER")));
        Assert.NotEqual("", library.Save(ref second, Sample("Taken")));
        Assert.Equal("", second);
        // Different names may lead to the same file name.
        Assert.Equal("", library.Save(ref second, Sample("Caf a walk")));
        Assert.Equal("Caf_a_walk_2.json", second);
        foreach (string name in new[] { "courses", "con", "森" })
        {
            string other = "";
            Assert.Equal("", library.Save(ref other, Sample(name)));
            Assert.StartsWith("course_", other);
        }

        Assert.All(new[] { @"..\secret.json", "../secret.json", "nothing.json", "" }, e => Assert.NotEqual("", library.Delete(e)));
        string outside = @"..\secret.json";
        Assert.NotEqual("", library.Save(ref outside, Sample("New")));
        Assert.Equal("Secret", Course.Parse(File.ReadAllText(folder["secret.json"]))!.Name);
        Assert.Equal("", library.Delete(second));
        Assert.False(File.Exists(folder[@"mine\" + second]));

        var good = Sample();
        Assert.Equal("", good.Check());
        Assert.All(new[] { good with { Name = "" }, good with { Name = "a\nb" }, good with { Points = [] }, good with { Points = [new(default, true, 1)] }, good with { Start = new(double.NaN, 0, 0) } },
            c => Assert.NotEqual("", c.Check()));
    }

    [Fact]
    public void Courses_that_came_with_the_mod_can_only_be_copied()
    {
        using var folder = new TempFolder();
        IniFile.Write(folder["a.json"], Sample("Theirs").Write());
        IniFile.Write(folder["b.json"], Sample("Mine").Write());
        IniFile.Write(folder["7.json"], Sample("Not in the index").Write());
        IniFile.Write(folder["courses.json"], """{"CourseList":[{"Name":"Theirs","Description":"1 mile."},5,{"Name":7}]}""");
        var library = Files(folder, "");
        Assert.Equal("Mine", Assert.Single(library.List()).Course.Name);
        Assert.Equal(["Not in the index", "Theirs"], library.Theirs().Select(c => c.Name));
        Assert.Equal("1 mile.", library.Theirs()[1].Description);
        string id = "a.json", copy = "";
        Assert.NotEqual("", library.Save(ref id, Sample("Other")));
        Assert.NotEqual("", library.Delete("a.json"));
        Assert.NotEqual("", library.Delete("7.json"));
        Assert.NotEqual("", library.Save(ref copy, Sample("theirs")));
        Assert.Equal("", library.Save(ref copy, Sample("My Theirs")));
        IniFile.Write(folder["courses.json"], "[");
        Assert.Equal(3, library.List().Count);
    }

    [Fact]
    public void Answers_only_its_own_page()
    {
        using var folder = new TempFolder();
        var page = new Page(folder, broken: true);
        Assert.Equal("<secret> A test", page.Api.Handle(new("GET", "/", "127.0.0.1:5", "")).Text);
        Assert.Equal(403, page.Api.Handle(new("GET", "/", "evil.example:5", "")).Status);
        Assert.Equal(403, page.Ask("courses", token: "").Status);
        Assert.Equal(403, page.Ask("courses", host: "evil.example").Status);
        Assert.Equal(404, page.Api.Handle(new("GET", "/../Program.cs", "127.0.0.1:5", "")).Status);
        Assert.Equal(404, page.Ask("world/mars").Status);
        Assert.Equal(404, page.Ask("save").Status); // not by only opening an address
        Assert.Equal(400, page.Ask("save", new() { ["course"] = 5 }).Status);
        Assert.Equal(400, page.Api.Handle(new("POST", "/api/plan", "127.0.0.1:5", "secret", "{")).Status);
        Assert.Equal(("failed", "failed"), ((string?)page.Wait("world/here")["state"], (string?)page.Wait("tours/here")["state"]));
        Assert.Equal(409, page.Ask("picture/map/here").Status);
    }

    [Fact]
    public void Plans_saves_and_opens_a_course_for_the_page()
    {
        using var folder = new TempFolder();
        var page = new Page(folder);
        var world = page.Wait("world/here");
        Assert.Equal(("ready", 2000, "Here", "map"), ((string?)world["state"], (int)world["reach"]!, (string?)world["places"]![0]!["name"], (string?)world["looks"]![0]!["id"]));
        Assert.Single(world["places"]!.AsArray());
        foreach (string picture in new[] { "picture/map/here", "tile/map/here/3/1" })
        {
            var answer = page.Ask(picture);
            Assert.Equal((200, "image/png", 0x89), (answer.Status, answer.Type, (int)answer.Body[0]));
        }
        Assert.All(new[] { "tile/map/here/4/0", "tile/map/here/0", "tile/", "tile/map/here/-1/1", "tile/map/here/x/1", "tile/map/mars/1/1", "tile/other/here/1/1", "picture/other/here", "picture/" },
            none => Assert.Equal(404, page.Ask(none).Status));

        JsonNode Snap(double x, double y, JsonNode? from = null) => page.Good("snap", new() { ["world"] = "here", ["x"] = x, ["y"] = y, ["from"] = from?.DeepClone() });
        var a = Snap(0, 9)["at"]!;
        var b = Snap(400, 9, a);
        Assert.True((bool)b["connected"]!);
        Assert.Null(Snap(0, 250)["at"]);
        Assert.Equal(400, page.Ask("snap", new() { ["world"] = "here", ["x"] = 1e9, ["y"] = 0 }).Status);
        Assert.Single(page.Good("levels", new() { ["world"] = "here", ["at"] = a.DeepClone(), ["from"] = null })["levels"]!.AsArray());
        JsonObject Asked(double mph) => new()
        {
            ["name"] = "Along", ["world"] = "here", ["mph"] = mph, ["start"] = a.DeepClone(),
            ["points"] = new JsonArray(new JsonObject { ["at"] = b["at"]!.DeepClone(), ["routed"] = true, ["range"] = 20 }),
        };

        foreach (var (mph, more) in new[] { (3.0, 1.0), (6.0, 2.0) })
        {
            var plan = page.Good("plan", Asked(mph));
            double metres = (double)plan["metres"]!, belt = (double)plan["beltMetres"]!, seconds = (double)plan["seconds"]!;
            Assert.InRange(metres, 399, 402);
            Assert.Equal(more, metres / belt, 2);
            Assert.Equal(mph, belt / seconds * PaceSelector.MphPerMps, 2);
        }

        string id = (string)page.Good("save", new() { ["id"] = "", ["course"] = Asked(3) })["id"]!;
        var saved = Assert.Single(page.Good("courses")["courses"]!.AsArray())!;
        Assert.Equal(id, (string?)saved["id"]);
        Assert.True(JsonNode.DeepEquals(a, saved["course"]!["start"]));
        Assert.Equal(422, page.Ask("save", new() { ["id"] = "", ["course"] = Asked(3) }).Status);
        Assert.Equal(422, page.Ask("delete", new() { ["id"] = @"..\x.json" }).Status);
        var mars = Asked(3);
        mars["world"] = "mars";
        Assert.Equal(404, page.Ask("save", new() { ["id"] = "", ["course"] = mars }).Status);
        // One that is in the mod's list is not the user's any more.
        File.WriteAllText(folder["courses.json"], """{"CourseList":[{"Name":"Along"}]}""");
        Assert.Empty(page.Good("courses")["courses"]!.AsArray());
        Assert.Equal("Along", (string?)page.Wait("tours/here")["courses"]![0]!["name"]);
    }
}
