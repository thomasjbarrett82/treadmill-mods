using System.Runtime.CompilerServices;
using System.Text;

namespace CourseBuilder.Tests;

public class LibertyCityTests
{
    static string Bundled([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "courses");
    static readonly Game Installed = TheGame.Open(null, null);

    [Fact]
    public void Reads_sizes_and_places_of_buildings()
    {
        var boxes = new Dictionary<uint, City.Box>();
        City.ReadSizes(["objs", "Tower, tex, 300, 0, 0, -10, -5, 0, 10, 5, 40, 0,0,0,20, a", "slod_x, t, 9000, 0,0,-10,-5,0,10,5,40", "broken, t, 1, 0, 0, a, b, c, d, e, f", "end", "2dfx", "other, tex, 300, 0, 0, -10, -5, 0, 10, 5, 40", "end"], boxes);
        Assert.Equal([City.Hash("tower")], boxes.Keys);
        Assert.Equal(0xCA2E9442u, City.Hash("a")); // the known value of this hash

        // At 100, 200, a quarter turn to the left.
        var file = new byte[68 + 48];
        BitConverter.GetBytes(3).CopyTo(file, 0);
        BitConverter.GetBytes(1).CopyTo(file, 4);
        float half = (float)Math.Sqrt(0.5);
        float[] numbers = [100, 200, 5, 0, 0, -half, half];
        for (int i = 0; i < 7; i++) BitConverter.GetBytes(numbers[i]).CopyTo(file, 68 + i * 4);
        BitConverter.GetBytes(City.Hash("tower")).CopyTo(file, 68 + 28);
        var found = new List<(double Top, Shape Shape)>();
        City.ReadPlaces(file, boxes, found);
        var (top, shape) = Assert.Single(found);
        Assert.Equal((45, true), (Math.Round(top), shape.Outline));
        Assert.Equal((95, 105, 190, 210), (Math.Round(shape.Corners.Min(c => c.X)), Math.Round(shape.Corners.Max(c => c.X)), Math.Round(shape.Corners.Min(c => c.Y)), Math.Round(shape.Corners.Max(c => c.Y))));
        for (int length = 0; length < file.Length; length++) City.ReadPlaces(file[..length], boxes, found);
        Assert.Single(found);
    }

    [Fact]
    public void Says_what_to_do_without_the_game() => Assert.Contains("--game", TheGame.Open(null, @"C:\no such folder").Missing);

    /// Passes without looking if the game is not installed.
    [Fact]
    public void Plans_every_course_on_the_games_map()
    {
        if (Installed.Missing != null) return;
        var world = Installed.Load();
        Assert.True(world.Streets.Lines.Count > 10000 && world.Signs.Count > 50);
        foreach (var course in CourseLibrary.Load([Bundled()]).Courses)
        {
            var draft = Draft.Of(course);
            var from = draft.Start;
            foreach (var stop in draft.Points)
            {
                var leg = Leg.Find(world, from, stop.At, stop.Routed);
                Assert.True(leg.Problem == "" && !leg.Warning.Contains("no road"), $"{course.Name}: {leg.Warning}");
                Assert.True(leg.Metres < from.Flat(stop.At) * 4 + 300, $"{course.Name}: {leg.Metres:0} m instead of {from.Flat(stop.At):0}");
                from = stop.At;
            }
        }
        Assert.All(Place.All, p => Assert.NotNull(world.Streets.Snap(p.At.X, p.At.Y, true, null, null)));
    }

    [Fact]
    public void Knows_the_mods_speeds()
    {
        Assert.InRange(Installed.Mps(3, IniFile.Parse("")) * PaceSelector.MphPerMps, 2.9, 3.1);
        Assert.True(Installed.Mps(6, IniFile.Parse("")) > 6 / PaceSelector.MphPerMps);
    }
}
