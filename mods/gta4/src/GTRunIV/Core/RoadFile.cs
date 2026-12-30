using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GTRunIV.Core;

/// Liberty City's roads and crosswalks, read from the game's own pc\data\cdimages\paths.img. Scripts can ask the game for
/// the nearest road, but not which roads it leads to. The format is worked out from the file itself: see README.md.
public sealed class RoadFile : IRoadMap
{
    const uint ImageMark = 0xA94E2A52;
    const int Block = 2048, NodeBytes = 32, LinkBytes = 8;
    const uint HighwayBit = 1u << 21, AlleyBit = 1u << 23, WaterBit = 1u << 25;

    /// Plumbers Skyway and the Broker - Dukes, Algonquin - Dukes and Northern Expressways, of which only parts are marked.
    static readonly HashSet<uint> Expressways = new() { 0x18EE05A0, 0xA4976668, 0xB6BE47F1, 0x32BBE75D };

    sealed class Node
    {
        public Node(RoadNode road, bool isRoad, bool alley, int[] links) => (Road, IsRoad, Alley, Links) = (road, isRoad, alley, links);
        public readonly RoadNode Road;
        public readonly bool IsRoad, Alley; // if not a road, a crosswalk
        public readonly int[] Links;
    }

    readonly Dictionary<int, Node> nodes = new();
    readonly HashSet<int> connected = new();

    RoadFile() { }

    /// The roads that can be walked to. A few short ones lead nowhere.
    public int RoadCount => connected.Count;
    public int CrosswalkCount => nodes.Values.Count(n => !n.IsRoad);
    public IEnumerable<RoadNode> Roads => connected.Select(id => nodes[id].Road);
    /// Both ends of each part of a crosswalk.
    public IEnumerable<(RoadNode A, RoadNode B)> Crosswalks => nodes.Values.Where(n => !n.IsRoad)
        .SelectMany(n => n.Links.Where(id => nodes.TryGetValue(id, out var to) && !to.IsRoad).Select(id => (n.Road, nodes[id].Road)));

    public static RoadFile Load(string path) => Parse(File.ReadAllBytes(path));

    /// Throws InvalidDataException if this is not such a file.
    public static RoadFile Parse(byte[] image)
    {
        try
        {
            var map = new RoadFile();
            if (BitConverter.ToUInt32(image, 0) != ImageMark || BitConverter.ToInt32(image, 4) != 3) throw new InvalidDataException("Not a version 3 image file");
            int count = BitConverter.ToInt32(image, 8), names = 20 + count * 16;
            for (int i = 0; i < count; i++)
            {
                int start = names;
                while (image[names] != 0) names++;
                string name = Encoding.ASCII.GetString(image, start, names++ - start);
                if (name.EndsWith(".nod", StringComparison.OrdinalIgnoreCase)) map.ReadArea(image, BitConverter.ToInt32(image, 20 + i * 16 + 8) * Block);
            }
            if (map.nodes.Count == 0) throw new InvalidDataException("It has no roads");
            map.Connect();
            return map;
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException) { throw new InvalidDataException("The file is damaged", e); }
    }

    void ReadArea(byte[] data, int at)
    {
        int count = BitConverter.ToInt32(data, at), roads = BitConverter.ToInt32(data, at + 4), linkCount = BitConverter.ToInt32(data, at + 12);
        int first = at + 16, links = first + count * NodeBytes;
        if (count < 0 || roads < 0 || linkCount < 0) throw new InvalidDataException("The file is damaged");
        for (int i = 0; i < count; i++)
        {
            int p = first + i * NodeBytes;
            uint flags = BitConverter.ToUInt32(data, p + 28);
            if ((flags & WaterBit) != 0) continue;
            int from = BitConverter.ToUInt16(data, p + 18), many = (int)(flags >> 16 & 15);
            if (from + many > linkCount) throw new InvalidDataException("The file is damaged");
            var to = new int[many];
            int lanes = 1;
            for (int k = 0; k < many; k++)
            {
                int l = links + (from + k) * LinkBytes;
                to[k] = Id(BitConverter.ToUInt16(data, l), BitConverter.ToUInt16(data, l + 2));
                lanes = Math.Max(lanes, (data[l + 5] & 7) + (data[l + 5] >> 3 & 7)); // each way
            }
            bool alley = (flags & AlleyBit) != 0, highway = (flags & HighwayBit) != 0 || Expressways.Contains(BitConverter.ToUInt32(data, p + 12));
            int id = Id(BitConverter.ToUInt16(data, p + 8), BitConverter.ToUInt16(data, p + 10));
            var road = new RoadNode(id, BitConverter.ToInt16(data, p + 20) / 8f, BitConverter.ToInt16(data, p + 22) / 8f, BitConverter.ToInt16(data, p + 24) / 128f,
                highway ? 4 : alley ? 1.5 : 1, alley ? 3 : Math.Min(lanes, 6) * 3 + 2); // the crosswalks show how wide the streets are
            nodes[id] = new Node(road, i < roads, alley, to);
        }
    }

    static int Id(int area, int node) => area << 16 | node;

    /// Finds the largest network of roads that lead to each other.
    void Connect()
    {
        var seen = new HashSet<int>();
        foreach (int start in nodes.Where(n => n.Value.IsRoad).Select(n => n.Key))
        {
            if (!seen.Add(start)) continue;
            var found = new List<int> { start };
            for (int i = 0; i < found.Count; i++)
                foreach (int next in nodes[found[i]].Links)
                    if (nodes.TryGetValue(next, out var node) && node.IsRoad && seen.Add(next)) found.Add(next);
            if (found.Count <= connected.Count) continue;
            connected.Clear();
            connected.UnionWith(found);
        }
    }

    public IEnumerable<RoadNode> Neighbours(RoadNode node) =>
        nodes.TryGetValue(node.Id, out var n) ? n.Links.Where(connected.Contains).Select(id => nodes[id].Road) : Enumerable.Empty<RoadNode>();

    /// The nearest road to a point, or null if there is none within 600 m. Without a height, the nearest on the map.
    public RoadNode? Nearest(double x, double y, double? z)
    {
        RoadNode? nearest = null;
        double best = 600 * 600;
        foreach (int id in connected)
        {
            var road = nodes[id].Road;
            double dx = road.X - x, dy = road.Y - y, dz = z is { } height ? (road.Z - height) * 3 : 0; // not the bridge overhead
            double distance = dx * dx + dy * dy + dz * dz;
            if (distance < best) (nearest, best) = (road, distance);
        }
        return nearest;
    }

    /// The streets and crosswalks around a point. Alleys and driveways are left out: people just walk across those.
    public StreetMap Streets(double x, double y, double z, double radius)
    {
        var map = new StreetMap();
        foreach (var pair in nodes)
        {
            var (id, node, at) = (pair.Key, pair.Value, pair.Value.Road);
            if (node.Alley || Math.Abs(at.X - x) > radius || Math.Abs(at.Y - y) > radius || Math.Abs(at.Z - z) > 8) continue;
            foreach (int other in node.Links)
            {
                if (!nodes.TryGetValue(other, out var target) || target.Alley || target.IsRoad != node.IsRoad) continue;
                if (node.IsRoad) map.AddStreet(ToSpot(at), ToSpot(target.Road));
                else map.AddCrosswalk(id, ToSpot(at), other, ToSpot(target.Road));
            }
        }
        return map;
    }

    static Spot ToSpot(RoadNode n) => new(n.X, n.Y, n.Z);
}
