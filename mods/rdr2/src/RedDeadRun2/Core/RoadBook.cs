using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace RedDeadRun2.Core;

/// The game's roads as a text file, which the mod writes and the course builder reads, as only scripts in the game can ask for them.
/// A line "roads 1 <count>", then for each point its number, position, cost and half width, and the numbers of the points it leads to.
public static class RoadBook
{
    public const string FileName = "roads.txt";
    const string Title = "roads 1 ";

    public static void Write(string path, IReadOnlyCollection<(RoadNode Node, IReadOnlyList<int> Links)> roads)
    {
        var text = new StringBuilder(Title).Append(roads.Count).Append('\n');
        foreach (var (n, links) in roads)
        {
            text.Append(FormattableString.Invariant($"{n.Id} {n.X:0.##} {n.Y:0.##} {n.Z:0.##} {n.Cost:0.##} {n.HalfWidth:0.##}"));
            foreach (int link in links) text.Append(' ').Append(link.ToString(CultureInfo.InvariantCulture));
            text.Append('\n');
        }
        IniFile.Write(path, text.ToString());
    }

    /// Throws InvalidDataException if this is not such a file, or not all of it.
    public static List<(RoadNode Node, int[] Links)> Read(string path)
    {
        try
        {
            string[] lines = File.ReadAllText(path).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || !lines[0].StartsWith(Title, StringComparison.Ordinal) || Whole(lines[0].Substring(Title.Length)) != lines.Length - 1)
                throw new InvalidDataException("The road map is not complete");
            var roads = new List<(RoadNode, int[])>(lines.Length);
            foreach (string line in lines.Skip(1))
            {
                string[] w = line.Split(' ');
                roads.Add((new RoadNode(Whole(w[0]), (float)Number(w[1]), (float)Number(w[2]), (float)Number(w[3]), Number(w[4]), Number(w[5])), w.Skip(6).Select(Whole).ToArray()));
            }
            return roads;
        }
        catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException) { throw new InvalidDataException("The road map is damaged", e); }
    }

    static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
