using System.Drawing;
using System.Globalization;
using System.Text;

namespace CourseBuilder;

/// Liberty City's land and buildings from above, as boxes. The models themselves are in encrypted files, which this leaves alone, but two
/// kinds of plain ones in pc\data\maps say how large each thing is (.ide, text) and where it stands (.wpl).
public static class City
{
    /// Around a thing's own middle.
    public readonly record struct Box(float X0, float Y0, float Z0, float X1, float Y1, float Z1)
    {
        public float Area => (X1 - X0) * (Y1 - Y0);
        public float Height => Z1 - Z0;
    }

    /// From the lowest top to the highest. Empty if the files are not there.
    public static List<Shape> Read(string game)
    {
        var found = new List<(double Top, Shape Shape)>();
        try
        {
            string maps = Path.Combine(game, @"pc\data\maps");
            var boxes = new Dictionary<uint, Box>();
            foreach (string file in Directory.EnumerateFiles(maps, "*.ide", SearchOption.AllDirectories)) ReadSizes(File.ReadLines(file, Encoding.Latin1), boxes);
            foreach (string file in Directory.EnumerateFiles(maps, "*.wpl", SearchOption.AllDirectories)) ReadPlaces(File.ReadAllBytes(file), boxes, found);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return [.. found.OrderBy(f => f.Top).Select(f => f.Shape)];
    }

    /// Lines in the sections objs and tobj: name, textures, distance, flags, 0, the box's low and high corner, and more.
    public static void ReadSizes(IEnumerable<string> lines, Dictionary<uint, Box> boxes)
    {
        bool wanted = false;
        foreach (string line in lines)
        {
            if (!line.Contains(',')) { wanted = line.Trim() is "objs" or "tobj"; continue; }
            if (!wanted) continue;
            string[] w = line.Split(',', StringSplitOptions.TrimEntries);
            // Those that stand for a whole district when it is far away.
            if (w.Length < 11 || w[0].Contains("slod", StringComparison.OrdinalIgnoreCase) || w[0].Contains("sooperlod", StringComparison.OrdinalIgnoreCase)) continue;
            var n = new float[6];
            bool good = true;
            for (int i = 0; i < 6; i++) good &= float.TryParse(w[5 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) && Math.Abs(n[i]) < 2000;
            if (good) boxes[Hash(w[0])] = new(n[0], n[1], n[2], n[3], n[4], n[5]);
        }
    }

    /// Version 3: 17 numbers, the second of which is how many things follow, 48 bytes each: position, rotation, the hash of the name, and more.
    public static void ReadPlaces(byte[] file, Dictionary<uint, Box> boxes, List<(double Top, Shape Shape)> found)
    {
        const int Header = 68, Each = 48;
        if (file.Length < Header || BitConverter.ToInt32(file, 0) != 3) return;
        int count = Math.Min(BitConverter.ToInt32(file, 4), (file.Length - Header) / Each);
        for (int i = 0; i < count; i++)
        {
            int at = Header + i * Each;
            float F(int n) => BitConverter.ToSingle(file, at + n * 4);
            if (!boxes.TryGetValue(BitConverter.ToUInt32(file, at + 28), out var box)) continue;
            double x = F(0), y = F(1), z = F(2), qx = -F(3), qy = -F(4), qz = -F(5), qw = F(6);
            if (!(Math.Abs(x) < 5000 && Math.Abs(y) < 5000 && Math.Abs(z) < 2000) || box.Area is < 60 or > 60000) continue;
            double turn = Math.Atan2(2 * (qw * qz + qx * qy), 1 - 2 * (qy * qy + qz * qz)), c = Math.Cos(turn), s = Math.Sin(turn);
            PointF Corner(float a, float b) => new((float)(x + a * c - b * s), (float)(y + a * s + b * c));
            double top = z + box.Z1;
            bool building = box.Height > 6 && box.Area < 6000;
            int light = 120 + (int)Math.Clamp(top, 0, 100);
            var colour = building ? Color.FromArgb(light - 12, light - 4, Math.Min(light + 14, 255)) : Color.FromArgb(0x8E, 0x8A, 0x74);
            // Land under all buildings.
            found.Add((building ? top : top - 10000, new([Corner(box.X0, box.Y0), Corner(box.X1, box.Y0), Corner(box.X1, box.Y1), Corner(box.X0, box.Y1)], colour, building)));
        }
    }

    /// The game's number for a name (Jenkins one-at-a-time).
    public static uint Hash(string name)
    {
        uint hash = 0;
        foreach (char c in name)
        {
            hash += char.ToLowerInvariant(c);
            hash += hash << 10;
            hash ^= hash >> 6;
        }
        hash += hash << 3;
        hash ^= hash >> 11;
        return hash + (hash << 15);
    }
}
