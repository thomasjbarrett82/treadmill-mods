using System.Collections.Generic;

namespace GTRunIV.Core;

/// Somewhere to start a walk.
public sealed class Place
{
    public Place(string area, string name, float x, float y, float z) => (Area, Name, At) = (area, name, new Point { X = x, Y = y, Z = z });
    public string Area { get; }
    public string Name { get; }
    public Point At { get; }

    /// The nearest point of the game's road map to each, except on Happiness Island, which has no roads.
    public static readonly IReadOnlyList<Place> All = new Place[]
    {
        new("Broker", "Hove Beach", 912, -456, 7.3f),
        new("Broker", "Firefly Island", 999, -753, 2.7f),
        new("Broker", "Firefly Projects", 1387, -423, 8.4f),
        new("Broker", "Beachgate", 1346, -798, 3.7f),
        new("Broker", "South Slopes", 1209, -178, 13.1f),
        new("Broker", "Outlook Park", 985, -161, 11.5f),
        new("Broker", "Rotterdam Hill", 926, 159, 17.0f),
        new("Broker", "East Hook docks", 789, -198, 2.5f),
        new("Broker", "BOABO, under the bridge", 858, 330, 2.5f),
        new("Broker", "Schottler Medical Center", 1228, 161, 15.8f),
        new("Broker", "Beechwood City", 1704, 195, 12.5f),
        new("Broker", "Broker Bridge, Broker end", 882, -426, 7.6f),
        new("Dukes", "Meadows Park (Monoglobe)", 1489, 524, 14.2f),
        new("Dukes", "Meadows Park museum", 1489, 728, 14.1f),
        new("Dukes", "Cerveza Heights", 1228, 435, 11.3f),
        new("Dukes", "Steinway", 1099, 900, 15.3f),
        new("Dukes", "Willis", 1759, 619, 14.1f),
        new("Dukes", "Francis International Airport", 2349, 389, 2.5f),
        new("Bohan", "South Bohan", 603, 1453, 5.1f),
        new("Bohan", "Boulevard", 499, 1972, 11.2f),
        new("Bohan", "Northern Gardens", 1136, 2000, 3.6f),
        new("Bohan", "Industrial (Triangle Club)", 1179, 1656, 7.9f),
        new("Bohan", "Little Bay", 1444, 1707, 7.8f),
        new("Algonquin", "Castle Gardens", -61, -779, 2.1f),
        new("Algonquin", "The Exchange", -185, -698, 2.0f),
        new("Algonquin", "City Hall", -211, -389, 6.4f),
        new("Algonquin", "Chinatown", 56, -396, 6.9f),
        new("Algonquin", "Broker Bridge, Algonquin end", 170, -400, 6.9f),
        new("Algonquin", "The Triangle", -204, -134, 6.8f),
        new("Algonquin", "Rotterdam Tower", -282, -50, 6.9f),
        new("Algonquin", "Meat Quarter piers", -564, 27, 1.8f),
        new("Algonquin", "Star Junction", -150, 261, 6.9f),
        new("Algonquin", "Zirconium Building", 28, 138, 6.9f),
        new("Algonquin", "Civilization Committee", 124, 373, 7.0f),
        new("Algonquin", "Middle Park, south gate", -364, 609, 6.9f),
        new("Algonquin", "Middle Park, inside the park", -122, 755, 6.8f),
        new("Algonquin", "Middle Park, north gate", -49, 1186, 6.9f),
        new("Algonquin", "Varsity Heights", -540, 1012, 4.4f),
        new("Algonquin", "Holland Hospital", -418, 1263, 10.5f),
        new("Algonquin", "Northwood", -298, 1497, 9.5f),
        new("Algonquin", "Colony Island", 473, 294, 3.8f),
        new("Algonquin", "Charge Island", 557, 956, 10.0f),
        new("Algonquin", "Happiness Island", -608, -820, 5),
        new("Alderney", "Westdyke casino", -1231, 1844, 2.7f),
        new("Alderney", "Westdyke hills", -1443, 1544, 7.6f),
        new("Alderney", "Leftwood", -1106, 1284, 11.8f),
        new("Alderney", "Alderney City", -1300, 976, 9.3f),
        new("Alderney", "Berchem", -1656, 734, 14.5f),
        new("Alderney", "Normandy (ferry terminal)", -1106, 636, 3.9f),
        new("Alderney", "Acter", -1618, 427, 12.2f),
        new("Alderney", "Tudor", -1646, 29, 4.4f),
        new("Alderney", "Port Tudor", -1226, -95, 1.6f),
        new("Alderney", "State Correctional Facility", -1002, -497, 1.0f),
    };
}
