using System.Collections.Generic;

namespace RedDeadRun2.Core;

/// Somewhere to start a walk.
public sealed class Place
{
    public Place(string area, string name, float x, float y, float z) => (Area, Name, At) = (area, name, new Point { X = x, Y = y, Z = z });
    public string Area { get; }
    public string Name { get; }
    /// A building there. The mod goes on to the nearest road.
    public Point At { get; }

    /// Positions are those of buildings in the game's map files, from the list in github.com/femga/rdr3_discoveries.
    public static readonly IReadOnlyList<Place> All = new Place[]
    {
        new("New Hanover", "Valentine", -309, 808, 118),
        new("New Hanover", "Valentine station", -181, 627, 113),
        new("New Hanover", "Flatneck Station", -332, -360, 87),
        new("New Hanover", "Cornwall Kerosene & Tar", 480, 680, 116),
        new("New Hanover", "Carmody Dell", 777, 847, 117),
        new("New Hanover", "Emerald Ranch", 1420, 378, 91),
        new("New Hanover", "Emerald Station", 1522, 443, 91),
        new("New Hanover", "Van Horn", 2946, 523, 45),
        new("New Hanover", "Annesburg", 2934, 1283, 43),
        new("Lemoyne", "Rhodes", 1326, -1292, 77),
        new("Lemoyne", "Rhodes station", 1235, -1294, 76),
        new("Lemoyne", "Caliga Hall", 1833, -1276, 45),
        new("Lemoyne", "Braithwaite Manor", 1011, -1771, 48),
        new("Lemoyne", "Shady Belle", 1897, -1863, 44),
        new("Lemoyne", "Lakay", 2230, -770, 45),
        new("Lemoyne", "Saint Denis: bank", 2644, -1293, 51),
        new("Lemoyne", "Saint Denis: market", 2827, -1317, 45),
        new("Lemoyne", "Saint Denis: tram depot", 2740, -1399, 45),
        new("Ambarino", "Fort Wallace", 344, 1474, 179),
        new("Ambarino", "Chez Porter", -415, 1753, 215),
        new("Ambarino", "Adler Ranch", -535, 2670, 319),
        new("Ambarino", "Colter", -1354, 2438, 307),
        new("West Elizabeth", "Strawberry", -1792, -387, 159),
        new("West Elizabeth", "Riggs Station", -1095, -575, 81),
        new("West Elizabeth", "Wallace Station", -1303, 395, 94),
        new("West Elizabeth", "Pronghorn Ranch", -2571, 350, 150),
        new("West Elizabeth", "Hanging Dog Ranch", -2218, 733, 121),
        new("West Elizabeth", "Manzanita Post", -1979, -1669, 116),
        new("West Elizabeth", "Beecher's Hope", -1640, -1361, 82),
        new("West Elizabeth", "Blackwater", -818, -1317, 45),
        new("New Austin", "Thieves' Landing", -1400, -2298, 43),
        new("New Austin", "MacFarlane's Ranch", -2398, -2380, 59),
        new("New Austin", "Armadillo", -3702, -2593, -15),
        new("New Austin", "Tumbleweed", -5512, -2912, -3),
        new("New Austin", "Benedict Point", -5226, -3472, -22),
    };
}
