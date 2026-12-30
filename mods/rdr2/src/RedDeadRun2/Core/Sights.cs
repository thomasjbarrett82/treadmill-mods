using System;
using System.Collections.Generic;

namespace RedDeadRun2.Core;

/// Something worth looking at. X, Y, Z is the point to look at.
public sealed class Sight
{
    public Sight(string name, double x, double y, double z, double range, double radius, double appeal) =>
        (Name, X, Y, Z, Range, Radius, Appeal) = (name, x, y, z, range, radius, appeal);

    public string Name { get; }
    public double X { get; }
    public double Y { get; }
    public double Z { get; }
    /// From how far away it is worth a look, in metres.
    public double Range { get; }
    /// Its size: the view is not blocked by anything this near to the point, as that is the sight itself.
    public double Radius { get; }
    /// 1 is as likely as an ordinary glance when close by.
    public double Appeal { get; }

    public double DistanceTo(double x, double y) => Math.Sqrt((X - x) * (X - x) + (Y - y) * (Y - y));

    /// Positions are those of buildings in the game's map files, from the list in github.com/femga/rdr3_discoveries.
    /// The heights above their floors are estimates.
    public static readonly IReadOnlyList<Sight> All = new Sight[]
    {
        // New Hanover
        new("Valentine saloon", -309, 808, 123, 120, 20, 1),
        new("Valentine station", -181, 627, 118, 150, 25, 1),
        new("Cornwall Kerosene & Tar", 480, 680, 128, 500, 60, 2),
        new("Emerald Ranch barn", 1410, 274, 95, 250, 30, 1),
        new("Van Horn lighthouse", 3036, 432, 65, 700, 20, 3),
        new("Annesburg mine", 2746, 1357, 78, 400, 50, 2),
        new("Annesburg coal breaker", 2886, 1397, 75, 400, 40, 2),
        // Lemoyne
        new("Braithwaite Manor", 1011, -1771, 56, 400, 40, 3),
        new("Caliga Hall tobacco barn", 1833, -1276, 51, 250, 30, 1),
        new("Shady Belle", 1897, -1863, 51, 300, 30, 2),
        new("Rhodes bank", 1289, -1303, 83, 150, 20, 1),
        new("Saint Denis theatre", 2546, -1298, 60, 200, 30, 2),
        new("Saint Denis bank", 2644, -1293, 60, 200, 30, 2),
        new("Saint Denis saloon", 2634, -1227, 60, 200, 25, 1),
        new("Bronte's mansion", 2372, -1216, 56, 300, 40, 2),
        new("Mayor's mansion", 2402, -1084, 56, 300, 40, 2),
        new("Grand Korrigan", 2871, -1405, 60, 500, 60, 3),
        // Ambarino
        new("Fort Wallace", 344, 1474, 187, 400, 50, 2),
        new("Strange statues", 807, 1924, 258, 100, 15, 2),
        // West Elizabeth
        new("Strawberry mayor's house", -1785, -358, 169, 200, 20, 1),
        new("Pronghorn Ranch house", -2571, 350, 157, 300, 30, 1),
        new("Blackwater bank", -815, -1277, 52, 250, 25, 1),
        new("Blackwater theatre", -778, -1362, 52, 250, 25, 1),
        // New Austin
        new("Armadillo saloon", -3703, -2593, -9, 200, 20, 1),
        new("Tumbleweed jail", -5530, -2928, 3, 200, 20, 1),
        new("Tumbleweed saloon", -5512, -2912, 3, 200, 20, 1),
    };
}
