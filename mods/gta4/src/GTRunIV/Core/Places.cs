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
        new("Broker", "Hove Beach", 912, -456, 14.6f),
        new("Broker", "Firefly Island", 999, -753, 5.5f),
        new("Broker", "Firefly Projects", 1387, -423, 16.9f),
        new("Broker", "Beachgate", 1346, -798, 7.4f),
        new("Broker", "South Slopes", 1209, -178, 26.1f),
        new("Broker", "Outlook Park", 985, -161, 22.9f),
        new("Broker", "Rotterdam Hill", 926, 159, 34.0f),
        new("Broker", "East Hook docks", 789, -198, 5.0f),
        new("Broker", "BOABO, under the bridge", 858, 330, 5.0f),
        new("Broker", "Schottler Medical Center", 1228, 161, 31.7f),
        new("Broker", "Beechwood City", 1704, 195, 25.0f),
        new("Broker", "Broker Bridge, Broker end", 882, -426, 15.3f),
        new("Dukes", "Meadows Park (Monoglobe)", 1489, 524, 28.4f),
        new("Dukes", "Meadows Park museum", 1489, 728, 28.2f),
        new("Dukes", "Cerveza Heights", 1228, 435, 22.6f),
        new("Dukes", "Steinway", 1099, 900, 30.7f),
        new("Dukes", "Willis", 1759, 619, 28.2f),
        new("Dukes", "Francis International Airport", 2349, 389, 5.0f),
        new("Bohan", "South Bohan", 603, 1453, 10.2f),
        new("Bohan", "Boulevard", 499, 1972, 22.4f),
        new("Bohan", "Northern Gardens", 1136, 2000, 7.2f),
        new("Bohan", "Industrial (Triangle Club)", 1179, 1656, 15.8f),
        new("Bohan", "Little Bay", 1444, 1707, 15.7f),
        new("Algonquin", "Castle Gardens", -61, -779, 4.2f),
        new("Algonquin", "The Exchange", -185, -698, 4.0f),
        new("Algonquin", "City Hall", -211, -389, 12.9f),
        new("Algonquin", "Chinatown", 56, -396, 13.8f),
        new("Algonquin", "Broker Bridge, Algonquin end", 170, -400, 13.8f),
        new("Algonquin", "The Triangle", -204, -134, 13.5f),
        new("Algonquin", "Rotterdam Tower", -282, -50, 13.8f),
        new("Algonquin", "Meat Quarter piers", -564, 27, 3.7f),
        new("Algonquin", "Star Junction", -150, 261, 13.9f),
        new("Algonquin", "Zirconium Building", 28, 138, 13.8f),
        new("Algonquin", "Civilization Committee", 124, 373, 14.0f),
        new("Algonquin", "Middle Park, south gate", -364, 609, 13.8f),
        new("Algonquin", "Middle Park, inside the park", -122, 755, 13.6f),
        new("Algonquin", "Middle Park, north gate", -49, 1186, 13.8f),
        new("Algonquin", "Varsity Heights", -540, 1012, 8.7f),
        new("Algonquin", "Holland Hospital", -418, 1263, 20.9f),
        new("Algonquin", "Northwood", -298, 1497, 19.0f),
        new("Algonquin", "Colony Island", 473, 294, 7.6f),
        new("Algonquin", "Charge Island", 557, 956, 19.9f),
        new("Algonquin", "Happiness Island", -608, -820, 5),
        new("Alderney", "Westdyke casino", -1231, 1844, 5.5f),
        new("Alderney", "Westdyke hills", -1443, 1544, 15.2f),
        new("Alderney", "Leftwood", -1106, 1284, 23.5f),
        new("Alderney", "Alderney City", -1300, 976, 18.6f),
        new("Alderney", "Berchem", -1656, 734, 28.9f),
        new("Alderney", "Normandy (ferry terminal)", -1106, 636, 7.7f),
        new("Alderney", "Acter", -1618, 427, 24.5f),
        new("Alderney", "Tudor", -1646, 29, 8.7f),
        new("Alderney", "Port Tudor", -1226, -95, 3.2f),
        new("Alderney", "State Correctional Facility", -1002, -497, 1.9f),
    };
}
