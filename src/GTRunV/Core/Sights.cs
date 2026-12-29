using System;
using System.Collections.Generic;

namespace GTRunV.Core;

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

    /// Most positions come from GTBikeV's list of destinations. The game itself does not mark its sights.
    public static readonly IReadOnlyList<Sight> All = new Sight[]
    {
        // Downtown
        new("Maze Bank Tower", -75, -818, 300, 3000, 60, 3),
        new("FIB Building", 150, -755, 240, 1500, 60, 2),
        new("IAA Building", 131, -635, 240, 1500, 60, 2),
        new("Mile High Club", -144, -947, 250, 1500, 60, 2),
        new("Maze Bank Plaza fountain", -105, -856, 42, 100, 15, 1),
        new("Maze Bank Arena", -324, -1969, 60, 900, 130, 2),
        new("La Puerta Freeway Bridge", -544, -2226, 115, 1500, 150, 2),
        new("Vinewood Racetrack and Casino", 925, 46, 110, 900, 90, 2),
        // Vinewood and the hills
        new("Vinewood Sign", 711, 1198, 345, 2500, 90, 3),
        new("Galileo Observatory", -439, 1076, 350, 2000, 60, 3),
        new("Oriental Theater", 293, 180, 115, 250, 35, 2),
        new("Vinewood Bowl", 686, 578, 140, 400, 60, 2),
        new("Sisyphus Theater", 205, 1167, 232, 350, 50, 1),
        new("Eclipse Towers", -770, 331, 220, 900, 50, 2),
        new("Richman Hotel", -1331, 341, 85, 400, 60, 1),
        new("Playboy Mansion", -1475, 167, 65, 250, 45, 1),
        new("Epsilon Building", -695, 83, 65, 200, 35, 1),
        new("University of San Andreas", -1697, 143, 80, 400, 80, 1),
        new("Kortz Center", -2244, 264, 185, 900, 90, 2),
        // Coast and south
        new("Del Perro Ferris Wheel", -1671, -1125, 35, 1200, 50, 3),
        new("Vespucci Skatepark", -1375, -1399, 7, 200, 40, 1),
        new("Cargo ship", 900, -2882, 30, 700, 120, 1),
        new("Pacific Bluffs Country Club", -3022, 40, 20, 300, 50, 1),
        new("Chumash Pier", -3427, 968, 12, 700, 80, 1),
        new("Marlowe Vineyards", -1869, 2096, 145, 500, 70, 1),
        // Blaine County
        new("Land Act Dam", 1660, -12, 165, 1000, 150, 2),
        new("NOOSE Headquarters", 2535, -384, 110, 700, 80, 1),
        new("Wind farm", 2027, 1843, 130, 1200, 200, 2),
        new("Palmer-Taylor Power Station", 2733, 1578, 80, 1200, 80, 2),
        new("Satellite dishes", 2035, 2953, 70, 1200, 100, 3),
        new("Quarry", 2954, 2783, 45, 500, 150, 1),
        new("Airplane graveyard", 2395, 3050, 58, 400, 60, 2),
        new("Fort Zancudo", -2148, 3032, 45, 1200, 250, 1),
        new("Calafia Train Bridge", -518, 4425, 88, 900, 100, 2),
        new("Raton Canyon waterfall", -540, 4402, 36, 300, 40, 2),
        // Mountains and north
        new("Mount Chiliad", 451, 5567, 790, 5000, 700, 3),
        new("Mount Gordo", 2877, 5911, 365, 2000, 350, 2),
        new("Mount Josiah", -1186, 3850, 485, 2500, 350, 2),
        new("El Gordo Lighthouse", 3431, 5174, 42, 1200, 30, 3),
        new("Paleto Forest Sawmill", -549, 5308, 105, 700, 60, 1),
        new("Paleto Bay Pier", -276, 6636, 10, 400, 60, 1),
    };
}
