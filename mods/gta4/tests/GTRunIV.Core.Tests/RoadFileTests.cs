using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using GTRunIV.Core;
using Xunit;

public class RoadFileTests
{
    sealed class Node(int area, float x, float y, float z, uint flags, uint street, params (int Area, int Node, int Lanes)[] links)
    {
        public readonly int Area = area;
        public readonly float X = x, Y = y, Z = z;
        public readonly uint Flags = flags, Street = street;
        public readonly (int Area, int Node, int Lanes)[] Links = links;
    }

    /// Builds an image as the game has it. Crosswalks come after the roads.
    static byte[] Image(params (Node[] Roads, Node[] Crosswalks)[] areas)
    {
        var files = areas.Select(area =>
        {
            var all = area.Roads.Concat(area.Crosswalks).ToList();
            var data = new MemoryStream();
            var to = new BinaryWriter(data);
            foreach (int n in new[] { all.Count, area.Roads.Length, area.Crosswalks.Length, all.Sum(n => n.Links.Length) }) to.Write(n);
            int first = 0;
            for (int i = 0; i < all.Count; i++)
            {
                var n = all[i];
                to.Write(0L);
                to.Write((ushort)n.Area); to.Write((ushort)i);
                to.Write(n.Street);
                to.Write((ushort)0); to.Write((ushort)first);
                to.Write((short)(n.X * 8)); to.Write((short)(n.Y * 8)); to.Write((short)(n.Z * 64));
                to.Write((ushort)0);
                to.Write(n.Flags | (uint)n.Links.Length << 16);
                first += n.Links.Length;
            }
            foreach (var l in all.SelectMany(n => n.Links)) { to.Write((ushort)l.Area); to.Write((ushort)l.Node); to.Write((byte)0); to.Write((byte)l.Lanes); to.Write((ushort)0); }
            return data.ToArray();
        }).ToList();
        var image = new MemoryStream();
        var writer = new BinaryWriter(image);
        writer.Write(0xA94E2A52); writer.Write(3); writer.Write(files.Count); writer.Write(0); writer.Write(0);
        int block = 1;
        foreach (var file in files)
        {
            int blocks = (file.Length + 2047) / 2048;
            writer.Write(0); writer.Write(0); writer.Write(block); writer.Write((ushort)blocks); writer.Write((ushort)0);
            block += blocks;
        }
        for (int i = 0; i < files.Count; i++) writer.Write(Encoding.ASCII.GetBytes($"nodes{i}.nod\0"));
        foreach (var file in files) { image.SetLength((image.Length + 2047) / 2048 * 2048); image.Position = image.Length; writer.Write(file); }
        return image.ToArray();
    }

    const uint Highway = 1 << 21, Alley = 1 << 23, Water = 1 << 25;

    static RoadFile Small() => RoadFile.Parse(Image(
        (new[]
        {
            new Node(0, 0, 0, 5, 0, 0, (0, 1, 9)),
            new Node(0, 100, 0, 5, Highway, 0, (0, 0, 9), (1, 0, 18)),
            new Node(0, 50, 5, 0, Water, 0),
            new Node(0, 10, 10, 5, 0, 0, (0, 4, 9)), // leads nowhere
            new Node(0, 10, 20, 5, 0, 0, (0, 3, 9)),
        }, new[] { new Node(0, 50, -9, 5, 0, 0, (0, 6, 9)), new Node(0, 50, 9, 5, 0, 0, (0, 5, 9)) }),
        (new[] { new Node(1, 200, 0, 5, 0, 0x18EE05A0, (0, 1, 18), (1, 1, 1)), new Node(1, 200, 50, 5, Alley, 0, (1, 0, 1)) }, new Node[0])));

    [Fact]
    public void Reads_roads_with_their_widths_and_costs()
    {
        var map = Small();
        Assert.Equal((4, 2), (map.RoadCount, map.CrosswalkCount));
        var start = map.Nearest(12, 12, null)!; // not the nearer road that leads nowhere
        Assert.Equal((0f, 0f, 5f, 1.0, 8.0), (start.X, start.Y, start.Z, start.Cost, start.HalfWidth));
        var highway = Assert.Single(map.Neighbours(start));
        Assert.Equal((4.0, 14.0), (highway.Cost, highway.HalfWidth));
        var expressway = map.Neighbours(highway).Single(n => n.X == 200); // in the next area
        Assert.Equal(4, expressway.Cost); // known by its name
        Assert.Equal((1.5, 3.0), map.Neighbours(expressway).Where(n => n.Y == 50).Select(n => (n.Cost, n.HalfWidth)).Single());
        Assert.Null(map.Nearest(5000, 0, null));
    }

    [Fact]
    public void Streets_are_crossed_at_the_crosswalk()
    {
        var streets = Small().Streets(50, 0, 5, 130);
        var via = streets.Via(new Spot(20, -9, 5), new Spot(20, 9, 5));
        Assert.Equal(new[] { (50.0, -9.0), (50.0, 9.0) }, via.Select(s => (s.X, s.Y)));
        Assert.Equal(Surface.Crosswalk, via[1].Surface);
    }

    [Fact]
    public void Refuses_a_damaged_file()
    {
        var good = Image((new[] { new Node(0, 0, 0, 0, 0, 0, (0, 1, 9)), new Node(0, 9, 0, 0, 0, 0, (0, 0, 9)) }, new Node[0]));
        Assert.Equal(2, RoadFile.Parse(good).RoadCount);
        Assert.Throws<InvalidDataException>(() => RoadFile.Parse(new byte[0]));
        Assert.Throws<InvalidDataException>(() => RoadFile.Parse(new byte[4096]));
        for (int length = 1; length < 2048 + 16 + 64 + 14; length += 7) Assert.Throws<InvalidDataException>(() => RoadFile.Parse(good.Take(length).ToArray()));
    }

    // --- the real map, if the game is installed ------------------------------------------

    static readonly string GameFile = Path.Combine(Environment.GetEnvironmentVariable("GTAIV_DIR") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Grand Theft Auto IV\GTAIV", @"pc\data\cdimages\paths.img");

    sealed class GameFactAttribute : FactAttribute
    {
        public GameFactAttribute() { if (!File.Exists(GameFile)) Skip = "Needs GTA IV. Set GTAIV_DIR if it is elsewhere."; }
    }

    static string Courses([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "courses");

    static double Distance(RoadNode n, Point p) => p.FlatDistanceTo(n.X, n.Y);

    [GameFact]
    public void Every_course_can_be_walked_and_is_as_long_as_it_says()
    {
        var map = RoadFile.Load(GameFile);
        Assert.InRange(map.RoadCount, 20000, 25000);
        foreach (var course in CourseLibrary.Load(new[] { Courses() }).Courses)
        {
            double metres = 0;
            var at = map.Nearest(course.StartPoint.X, course.StartPoint.Y, course.StartPoint.Z)!;
            Assert.True(Distance(at, course.StartPoint) < 1);
            foreach (var point in course.WayPointList)
            {
                var to = map.Nearest(point.X, point.Y, point.Z)!;
                Assert.True(Distance(to, point) < 1);
                var search = new RoadSearch(map, at, to);
                search.Run(int.MaxValue);
                metres += search.Result!.Zip(search.Result!.Skip(1), (a, b) => a.DistanceTo(b)).Sum();
                at = to;
            }
            Assert.Contains((metres / 1609.344).ToString(" 0.0", System.Globalization.CultureInfo.InvariantCulture) + " miles", course.Description);
        }
    }

    [GameFact]
    public void Every_place_and_destination_is_on_a_road()
    {
        var map = RoadFile.Load(GameFile);
        foreach (var place in Place.All.Where(p => p.Name != "Happiness Island"))
            Assert.True(Distance(map.Nearest(place.At.X, place.At.Y, place.At.Z)!, place.At) < 2, place.Name);
        foreach (var to in CourseLibrary.Load(new[] { Courses() }).Destinations)
            Assert.True(Distance(map.Nearest(to.X, to.Y, to.Z)!, to) < 1, to.Name);
    }

    /// A wrong height puts the character under the street. These were measured by walking there in the game.
    [GameFact]
    public void Heights_are_those_of_the_game()
    {
        var map = RoadFile.Load(GameFile);
        Assert.InRange(map.Nearest(912, -556.2, null)!.Z, 12.6, 13.6);
        Assert.InRange(map.Nearest(912, -455.8, null)!.Z, 14.0, 15.2);
        var library = CourseLibrary.Load(new[] { Courses() });
        var points = library.Courses.SelectMany(c => c.WayPointList.Append(c.StartPoint)).Concat(library.Destinations)
            .Concat(Place.All.Where(p => p.Name != "Happiness Island").Select(p => p.At));
        Assert.All(points, p => Assert.InRange(map.Nearest(p.X, p.Y, p.Z)!.Z - p.Z, -0.2, 0.2));
    }

    [GameFact]
    public void Crosswalks_of_the_city_cross_its_streets()
    {
        var map = RoadFile.Load(GameFile);
        var streets = map.Streets(-47, 621, 14, 130); // a corner of Middle Park
        var via = streets.Via(new Spot(-60, 604, 14), new Spot(-35, 604, 14));
        Assert.Contains(via, s => s.Surface == Surface.Crosswalk);
    }
}
