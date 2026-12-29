using System.Collections.Generic;

namespace GTRunV.Core;

/// Somewhere to start a walk.
public sealed class Place
{
    public Place(string area, string name, float x, float y, float z) => (Area, Name, At) = (area, name, new Point { X = x, Y = y, Z = z });
    public string Area { get; }
    public string Name { get; }
    public Point At { get; }

    /// Most positions come from GTBikeV's list of destinations.
    public static readonly IReadOnlyList<Place> All = new Place[]
    {
        new("Los Santos", "Del Perro Pier", -1850, -1232, 13),
        new("Los Santos", "Vespucci Beach", -1600, -1042, 13),
        new("Los Santos", "Vespucci Skatepark", -1375, -1399, 6.1f),
        new("Los Santos", "Little Seoul", -890, -853, 20.6f),
        new("Los Santos", "Maze Bank Plaza", -105, -856, 41.1f),
        new("Los Santos", "Little Portola", -635, -242, 38.2f),
        new("Los Santos", "Strawberry (Franklin's old house)", -14, -1445, 30.6f),
        new("Los Santos", "Maze Bank Arena", -251, -2030, 30),
        new("Los Santos", "International Airport", -1035, -2734, 13.8f),
        new("Los Santos", "Elysian Island", 338, -2716, 38.5f),
        new("Los Santos", "El Burro Heights", 1384, -2057, 52),
        new("Los Santos", "Mirror Park", 1070, -712, 58.5f),
        new("Los Santos", "Diamond Casino", 925, 46, 80.9f),
        new("Vinewood and Rockford Hills", "Oriental Theater, Vinewood", 293, 180, 104.3f),
        new("Vinewood and Rockford Hills", "Eclipse Towers", -775, 312, 85.7f),
        new("Vinewood and Rockford Hills", "Richman Hotel", -1331, 341, 64.1f),
        new("Vinewood and Rockford Hills", "Los Santos Golf Club", -1337, 59, 55.2f),
        new("Vinewood and Rockford Hills", "University of San Andreas", -1697, 143, 64.4f),
        new("Vinewood and Rockford Hills", "Vinewood Bowl", 685, 573, 131),
        new("Vinewood and Rockford Hills", "Vinewood Hills (Franklin's new house)", 8, 548, 175.5f),
        new("Vinewood and Rockford Hills", "Sisyphus Theater", 205, 1167, 227),
        new("Vinewood and Rockford Hills", "Vinewood Sign", 711, 1198, 348.5f),
        new("West coast", "Pacific Bluffs Country Club", -3022, 40, 13.6f),
        new("West coast", "Kortz Center", -2244, 264, 174.6f),
        new("West coast", "Chumash", -3193, 1100, 20.2f),
        new("West coast", "Chumash Pier", -3427, 968, 8.3f),
        new("West coast", "Marlowe Vineyards", -1869, 2096, 139.1f),
        new("Blaine County", "Land Act Dam", 1660, -12, 170),
        new("Blaine County", "NOOSE Headquarters", 2535, -384, 93),
        new("Blaine County", "Wind Farm", 2354, 1830, 101.1f),
        new("Blaine County", "Rebel Radio", 736, 2583, 79.6f),
        new("Blaine County", "Quarry", 2954, 2783, 41),
        new("Blaine County", "Satellite Dishes", 2062, 2942, 47.4f),
        new("Blaine County", "Sandy Shores Airfield", 1747, 3274, 41.1f),
        new("Blaine County", "Sandy Shores (Trevor's trailer)", 1986, 3812, 32.2f),
        new("Blaine County", "Stab City", 127, 3714, 46.8f),
        new("Blaine County", "Grapeseed (McKenzie Airfield)", 2122, 4796, 41.1f),
        new("Blaine County", "Raton Canyon", -175, 4244, 44.1f),
        new("Mountains and north coast", "Mount Chiliad", 495, 5586, 794),
        new("Mountains and north coast", "Mount Gordo", 2878, 5911, 369.6f),
        new("Mountains and north coast", "Mount Josiah", -1186, 3850, 489.1f),
        new("Mountains and north coast", "Paleto Bay (sheriff's office)", -467, 6014, 32),
        new("Mountains and north coast", "Paleto Bay Pier", -276, 6636, 7.4f),
    };
}
