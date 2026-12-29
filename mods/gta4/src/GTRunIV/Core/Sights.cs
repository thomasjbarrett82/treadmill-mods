using System;
using System.Collections.Generic;

namespace GTRunIV.Core;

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

    /// Positions and heights are those of the buildings in the game's own map files.
    public static readonly IReadOnlyList<Sight> All = new Sight[]
    {
        // Algonquin
        new("Rotterdam Tower", -284, -100, 330, 3000, 60, 3),
        new("Zirconium Building", -3, 179, 240, 2000, 50, 3),
        new("GetaLife Building", 24, 66, 160, 1200, 60, 2),
        new("BAWSAQ Building", -141, 203, 210, 1200, 50, 2),
        new("Civilization Committee", 176, 364, 100, 900, 60, 2),
        new("Municipal Building", -95, -408, 130, 900, 70, 2),
        new("City Hall", -179, -338, 35, 300, 40, 1),
        new("The Exchange towers", 187, -614, 200, 1800, 70, 2),
        new("Middle Park fountain", -236, 749, 7, 250, 40, 2),
        new("Middle Park arch", -333, 934, 25, 250, 20, 1),
        new("Holland Hospital", -415, 1302, 70, 600, 50, 1),
        new("Meat Quarter piers", -681, -13, 8, 500, 90, 1),
        new("Castle Gardens cranes", 91, -902, 60, 700, 90, 1),
        // On the water
        new("Statue of Happiness", -608, -755, 75, 2500, 60, 3),
        new("Broker Bridge", 495, -408, 65, 2000, 200, 3),
        new("Algonquin Bridge", 500, 250, 90, 2000, 250, 3),
        // Broker and Dukes
        new("Firefly Island big wheel", 1002, -654, 40, 1200, 40, 3),
        new("Firefly Island parachute tower", 910, -627, 60, 1200, 30, 2),
        new("The Screamer", 1164, -605, 28, 700, 70, 3),
        new("Cargo ship in East Hook", 709, -258, 30, 700, 60, 1),
        new("Old sugar factory", 772, 430, 50, 700, 50, 1),
        new("Schottler Medical Center", 1225, 205, 55, 600, 45, 1),
        new("Monoglobe", 1489, 564, 40, 1000, 40, 3),
        new("Meadows Park museum", 1489, 701, 33, 400, 50, 1),
        new("Airport control tower", 2629, 416, 75, 1500, 30, 2),
        // Bohan
        new("Triangle Club", 1175, 1688, 22, 250, 40, 1),
        // Alderney
        new("Alderney City towers", -1310, 960, 140, 1800, 80, 2),
        new("Westdyke mansion", -1144, 1660, 45, 350, 40, 1),
        new("Westdyke casino", -1235, 1884, 18, 400, 70, 1),
        new("Alderney ferry terminal", -1034, 635, 35, 700, 70, 1),
        new("Alderney State Correctional Facility", -1070, -372, 18, 500, 90, 1),
    };
}
