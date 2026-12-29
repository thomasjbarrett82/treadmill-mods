#include "Core/Places.h"

#include <vector>

namespace SkyRun
{
    /// The nearest point of the game's own roads to each map marker, or of its other walkable ground if no road is near.
    static constexpr Place places[] = {
        { "Cities", "Whiterun", 0x01A26F, { 19848, -7493, -3613 } },
        { "Cities", "Solitude", 0x037EDF, { -65010, 104614, -8410 } },
        { "Cities", "Windhelm", 0x01691D, { 135005, 35636, -12460 } },
        { "Cities", "Riften", 0x016BB4, { 173394, -96573, 11105 } },
        { "Cities", "Markarth", 0x016D71, { -173997, 5338, -3387 } },
        { "Whiterun Hold", "Whiterun Stables", Tamriel, { 17530, -10965, -4699 } },
        { "Whiterun Hold", "Riverwood", Tamriel, { 21925, -44845, -145 } },
        { "Whiterun Hold", "Rorikstead", Tamriel, { -84349, 6901, -4298 } },
        { "Whiterun Hold", "Western Watchtower", Tamriel, { 2233, -12623, -5402 } },
        { "Whiterun Hold", "Honningbrew Meadery", Tamriel, { 30936, -16773, -4430 } },
        { "Whiterun Hold", "Fort Greymoor", Tamriel, { -12883, -10090, -5577 } },
        { "Whiterun Hold", "Valtheim Towers", Tamriel, { 74714, -1218, -5050 } },
        { "Whiterun Hold", "Halted Stream Camp", Tamriel, { 16513, 18834, -4604 } },
        { "Whiterun Hold", "High Hrothgar", Tamriel, { 51729, -36477, 22995 } },
        { "Falkreath Hold", "Falkreath", Tamriel, { -30364, -86214, -3115 } },
        { "Falkreath Hold", "Helgen", Tamriel, { 18358, -79984, 8401 } },
        { "Falkreath Hold", "The Guardian Stones", Tamriel, { 3062, -58943, 1388 } },
        { "Falkreath Hold", "The Lady Stone", Tamriel, { -32491, -55659, 727 } },
        { "Falkreath Hold", "Half-Moon Mill", Tamriel, { -43139, -57433, 791 } },
        { "Falkreath Hold", "Bleak Falls Barrow", Tamriel, { 3006, -40844, 4247 } },
        { "Falkreath Hold", "Pinewatch", Tamriel, { -7146, -77213, 2029 } },
        { "The Reach", "Markarth Stables", Tamriel, { -171265, 5922, -3944 } },
        { "The Reach", "Karthwasten", Tamriel, { -132780, 38443, -6206 } },
        { "The Reach", "Kolskeggr Mine", Tamriel, { -148670, 14367, -6060 } },
        { "The Reach", "Old Hroldan", Tamriel, { -114541, -6809, -5307 } },
        { "The Reach", "Karthspire", Tamriel, { -132418, 6181, -7126 } },
        { "The Reach", "Bard's Leap Summit", Tamriel, { -91707, -36131, 1579 } },
        { "Haafingar", "Solitude Sawmill", Tamriel, { -78242, 91178, -13823 } },
        { "Haafingar", "Dragon Bridge", Tamriel, { -102037, 82901, -12231 } },
        { "Haafingar", "Solitude Lighthouse", Tamriel, { -47495, 128620, -12724 } },
        { "Haafingar", "Thalmor Embassy", Tamriel, { -79086, 111328, -2609 } },
        { "Haafingar", "Katla's Farm", Tamriel, { -74272, 96283, -11507 } },
        { "Haafingar", "Statue to Meridia", Tamriel, { -93994, 98969, -7023 } },
        { "Hjaalmarch", "Morthal", Tamriel, { -38236, 66263, -13808 } },
        { "Hjaalmarch", "Labyrinthian", Tamriel, { -18498, 42077, -8189 } },
        { "Hjaalmarch", "Stonehills", Tamriel, { -7317, 64213, -11473 } },
        { "Hjaalmarch", "Fort Snowhawk", Tamriel, { -58124, 68362, -12301 } },
        { "The Pale", "Dawnstar", Tamriel, { 31464, 106893, -13966 } },
        { "The Pale", "Nightgate Inn", Tamriel, { 73820, 46043, -6270 } },
        { "The Pale", "Fort Dunstad", Tamriel, { 30350, 63140, -9379 } },
        { "The Pale", "Hall of the Vigilant", Tamriel, { 19827, 67447, -8740 } },
        { "The Pale", "Weynon Stones", Tamriel, { 44716, 46969, -9143 } },
        { "Winterhold", "Winterhold", Tamriel, { 109177, 102917, -9012 } },
        { "Winterhold", "College of Winterhold", Tamriel, { 116154, 111503, -7744 } },
        { "Winterhold", "Shrine of Azura", Tamriel, { 111549, 76049, 1121 } },
        { "Winterhold", "Fort Kastav", Tamriel, { 112338, 56404, -3386 } },
        { "Winterhold", "Saarthal", Tamriel, { 92764, 91827, -11553 } },
        { "Eastmarch", "Windhelm Stables", Tamriel, { 135772, 26153, -12447 } },
        { "Eastmarch", "Kynesgrove", Tamriel, { 134997, 11445, -12188 } },
        { "Eastmarch", "Darkwater Crossing", Tamriel, { 120378, -33928, -9772 } },
        { "Eastmarch", "Mixwater Mill", Tamriel, { 108504, -6785, -13089 } },
        { "Eastmarch", "Fort Amol", Tamriel, { 98069, -23793, -9386 } },
        { "Eastmarch", "Eldergleam Sanctuary", Tamriel, { 119887, -22447, -9976 } },
        { "The Rift", "Riften Stables", Tamriel, { 173934, -90741, 10977 } },
        { "The Rift", "Ivarstead", Tamriel, { 76245, -64277, 10807 } },
        { "The Rift", "Shor's Stone", Tamriel, { 162958, -60259, 7087 } },
        { "The Rift", "Sarethi Farm", Tamriel, { 112608, -71037, 11524 } },
        { "The Rift", "Heartwood Mill", Tamriel, { 132954, -95764, 10727 } },
        { "The Rift", "Fort Greenwall", Tamriel, { 168000, -72312, 8448 } },
        { "The Rift", "Goldenglow Estate", Tamriel, { 155607, -96847, 10907 } },
        { "The Rift", "Autumnwatch Tower", Tamriel, { 84019, -99686, 15687 } },
    };

    /// Where the game has its map markers, raised by a guess at the height of what is there. All are in Skyrim's
    /// outdoor world; the cities stand at the same coordinates in theirs.
    static constexpr Sight sights[] = {
        { "Throat of the World", { 56368, -48511, 36379 }, 6000, 2500, 4 },
        { "High Hrothgar", { 52071, -36267, 23269 }, 3500, 60, 3 },
        { "Dragonsreach", { 26872, 209, 94 }, 2000, 90, 3 },
        { "Bleak Falls Barrow", { 1482, -41162, 6567 }, 1500, 60, 3 },
        { "Blue Palace", { -51766, 100955, -6446 }, 2000, 150, 3 },
        { "Palace of the Kings", { 134899, 41679, -10022 }, 1200, 150, 3 },
        { "Mistveil Keep", { 173482, -99979, 12572 }, 600, 90, 2 },
        { "Understone Keep", { -178916, 3565, -783 }, 600, 90, 2 },
        { "College of Winterhold", { 116259, 111530, -5620 }, 1500, 90, 3 },
        { "Shrine of Azura", { 111395, 77770, 3780 }, 1500, 20, 3 },
        { "Statue to Meridia", { -94075, 99077, -6185 }, 800, 20, 2 },
        { "Solitude Lighthouse", { -47782, 128632, -11858 }, 900, 15, 2 },
        { "Frostflow Lighthouse", { 64340, 88971, -4105 }, 900, 15, 2 },
        { "Valtheim Towers", { 74450, -1044, -3453 }, 500, 25, 2 },
        { "Labyrinthian", { -18641, 42159, -7289 }, 600, 80, 2 },
        { "Western Watchtower", { 1660, -14699, -4132 }, 600, 15, 2 },
        { "Whitewatch Tower", { 31343, 12926, -4295 }, 500, 15, 1 },
        { "The Guardian Stones", { 2807, -59216, 1576 }, 150, 8, 2 },
        { "Dragon Bridge", { -102148, 82900, -11650 }, 350, 40, 2 },
        { "Fort Greymoor", { -13759, -8448, -4852 }, 500, 50, 1 },
        { "Fort Dunstad", { 28971, 61699, -7836 }, 500, 50, 1 },
        { "Fort Amol", { 100336, -22861, -8613 }, 500, 50, 1 },
        { "Fort Snowhawk", { -57034, 69662, -10455 }, 500, 50, 1 },
        { "Thalmor Embassy", { -79067, 111308, -2042 }, 500, 40, 1 },
        { "Goldenglow Estate", { 155666, -97517, 11680 }, 500, 40, 1 },
        { "Mzinchaleft", { 6984, 83956, -10251 }, 600, 60, 2 },
        { "Volskygge", { -130324, 92287, -5920 }, 900, 50, 2 },
        { "Ragnvald", { -173684, 26640, 709 }, 900, 50, 2 },
        { "Sundered Towers", { -117984, 27872, 2840 }, 600, 30, 1 },
        { "Lost Valley Redoubt", { -89950, -36677, 2708 }, 900, 60, 2 },
        { "Mount Anthor", { 95163, 67275, 959 }, 1200, 80, 2 },
        { "Autumnwatch Tower", { 84059, -99526, 16698 }, 600, 20, 1 },
        { "Sleeping Tree Camp", { -39379, -18164, -5059 }, 300, 10, 2 },
        { "Honningbrew Meadery", { 30930, -17711, -4011 }, 250, 20, 1 },
        { "Karthspire", { -132337, 6656, -6463 }, 600, 50, 1 },
        { "Shearpoint", { 69754, 19534, 2107 }, 900, 60, 1 },
        { "Secunda's Kiss", { -3030, -28057, -3392 }, 400, 20, 1 },
    };

    std::span<const Place> Place::All() { return places; }
    std::span<const Sight> Sight::All() { return sights; }

    const Place* Place::Random(std::uint32_t world, const Vec3& here, std::mt19937& random)
    {
        std::vector<const Place*> near, rest;
        for (auto& p : places)
        {
            double metres = (p.at - here).Flat() / UnitsPerMetre;
            if (p.world == world && metres > 300) (metres < 2000 ? near : rest).push_back(&p);
        }
        if (near.empty() && !rest.empty()) near.push_back(*std::ranges::min_element(rest, {}, [&](const Place* p) { return (p->at - here).Flat(); }));
        return near.empty() ? nullptr : near[random() % near.size()];
    }
}
