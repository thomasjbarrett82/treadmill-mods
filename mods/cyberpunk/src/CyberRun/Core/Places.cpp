#include "Core/Places.h"

#include <algorithm>
#include <vector>

namespace CyberRun
{
    static constexpr Place places[] = {
        { "Kabuki Market", "Watson", { -1157.7f, 2011.5f, 11.8f } },
        { "Bellevue Overwalk", "Watson", { -1128.9f, 1486.4f, 30.2f } },
        { "Allen St South", "Watson", { -1085.3f, 1313.1f, 5.4f } },
        { "Afterlife", "Watson", { -1467.9f, 1059.3f, 22.7f } },
        { "Bradbury & Buran", "Watson", { -1556.5f, 1248.4f, 18.9f } },
        { "Goldsmith St", "Watson", { -1518.3f, 1552.6f, 18.2f } },
        { "Clarendon St", "Watson", { -1969.4f, 1186.6f, 12.2f } },
        { "MedCenter", "Watson", { -1398.6f, 1757.3f, 16.3f } },
        { "Martin St", "Watson", { -1418.0f, 2224.3f, 18.2f } },
        { "Northside Docks", "Watson", { -1870.6f, 2700.3f, 7.2f } },
        { "Ebunike Docks", "Watson", { -1478.5f, 2956.1f, 7.0f } },
        { "All Foods Plant", "Watson", { -717.3f, 2183.3f, 52.9f } },
        { "Ring Road", "City Center", { -1144.9f, 133.3f, 7.4f } },
        { "Arasaka Tower", "City Center", { -1450.3f, 48.8f, 16.1f } },
        { "Memorial Park", "City Center", { -1328.8f, -39.9f, -3.8f } },
        { "Reconciliation Park", "City Center", { -1619.0f, -334.3f, -13.7f } },
        { "Downtown North", "City Center", { -1521.7f, 678.3f, 8.9f } },
        { "Downtown Central", "City Center", { -2119.5f, 261.0f, 7.9f } },
        { "Gold Beach Marina", "City Center", { -2386.8f, 87.3f, 12.0f } },
        { "Cherry Blossom Market", "Westbrook", { -704.2f, 951.4f, 11.8f } },
        { "Jig-Jig Street", "Westbrook", { -644.2f, 886.8f, 19.7f } },
        { "Silk Road West", "Westbrook", { -694.4f, 404.2f, 19.4f } },
        { "Skyline & Salinas", "Westbrook", { -456.1f, 1405.4f, 37.3f } },
        { "Dark Matter", "Westbrook", { -308.7f, 218.2f, 28.6f } },
        { "Gold Niwaki Plaza", "Westbrook", { -229.3f, 302.5f, 29.3f } },
        { "Lele Park", "Westbrook", { -176.7f, -88.0f, 7.2f } },
        { "Columbarium", "Westbrook", { 148.6f, 575.0f, 117.1f } },
        { "North Oak Sign", "Westbrook", { 284.1f, 799.6f, 146.4f } },
        { "Drive-In Theater", "Westbrook", { -78.0f, 1989.6f, 100.9f } },
        { "El Coyote Cojo", "Heywood", { -1327.8f, -1009.6f, 12.3f } },
        { "Embers", "Heywood", { -1773.1f, -514.6f, 10.1f } },
        { "Valentino Alley", "Heywood", { -1607.0f, -1178.7f, 25.1f } },
        { "Cannery Plaza", "Heywood", { -2437.1f, -549.7f, 6.9f } },
        { "Parque del Mar", "Heywood", { -2304.0f, -1106.2f, 14.1f } },
        { "Palms View Plaza", "Heywood", { -2357.8f, -815.0f, 12.9f } },
        { "College St", "Heywood", { -981.9f, -599.9f, 8.2f } },
        { "Delamain HQ", "Heywood", { -890.3f, -84.7f, 7.2f } },
        { "Red Dirt Bar", "Santo Domingo", { -739.4f, -976.0f, 7.7f } },
        { "Megabuilding H4", "Santo Domingo", { -966.1f, -1774.1f, 10.9f } },
        { "Republic East", "Santo Domingo", { 122.6f, -630.7f, 7.4f } },
        { "Kendal Park", "Santo Domingo", { 364.7f, -1693.1f, 9.3f } },
        { "Rancho Coronado South", "Santo Domingo", { -500.3f, -1856.2f, 7.3f } },
        { "Dam Viewpoint", "Santo Domingo", { 773.9f, -2108.5f, 172.7f } },
        { "Pacifica Pier", "Pacifica", { -1867.7f, -1634.7f, 18.0f } },
        { "Grand Imperial Mall", "Pacifica", { -2184.8f, -2205.1f, 11.7f } },
        { "Chapel", "Pacifica", { -1774.7f, -1943.6f, 56.5f } },
        { "West Wind Apartments", "Pacifica", { -2648.4f, -2479.6f, 17.2f } },
        { "Sunset Motel", "Badlands", { 1635.9f, -742.6f, 49.6f } },
        { "Rocky Ridge", "Badlands", { 2529.7f, -94.7f, 81.9f } },
        { "Mobile Camp", "Badlands", { 3477.4f, -388.9f, 133.0f } },
        { "The Dam", "Badlands", { 879.4f, -2992.3f, 204.3f } },
        { "Lake Farm", "Badlands", { 911.4f, -3498.6f, 184.2f } },
        { "Fuel Station", "Badlands", { -1796.1f, -4327.2f, 74.4f } },
        { "Las Palapas Motel", "Badlands", { -1350.8f, -3706.3f, 55.6f } },
        { "Oil Fields", "Badlands", { -1832.2f, 3720.6f, 6.5f } },
    };

    /// Towers are looked at some way up, not at the top. The points inside buildings are where the game has rooms.
    static constexpr Sight sights[] = {
        { "Arasaka Tower", { -1425, 115, 320 }, 2000, 110, 3 },
        { "Konpeki Plaza", { -2215, 1772, 200 }, 1200, 80, 2 },
        { "Megabuilding H8", { -690, 845, 170 }, 700, 80, 2 },
        { "Megabuilding H10", { -1370, 1260, 115 }, 600, 80, 2 },
        { "Megabuilding H2", { -2132, -1107, 90 }, 500, 90, 1 },
        { "Megabuilding H4", { -966, -1774, 70 }, 500, 90, 1 },
        { "Megabuilding H6", { -228, -839, 70 }, 500, 90, 1 },
        { "Dark Matter", { -365, 265, 170 }, 600, 60, 1.5 },
        { "Embers", { -1796, -527, 74 }, 400, 50, 1 },
        { "Cherry Blossom Market", { -704, 951, 18 }, 150, 20, 1.5 },
        { "Jig-Jig Street", { -644, 887, 24 }, 150, 20, 1.5 },
        { "The North Oak sign", { 197, 874, 160 }, 1000, 30, 2.5 },
        { "The Arasaka estate", { 290, 1022, 235 }, 700, 60, 1.5 },
        { "The unfinished casino", { 934, 1459, 242 }, 900, 60, 1.5 },
        { "The Columbarium", { 154, 577, 125 }, 300, 40, 1 },
        { "The Pacifica ferris wheel", { -2442, -2178, 45 }, 1000, 40, 3 },
        { "The fallen ferris wheel", { 445, -1672, 18 }, 500, 35, 2 },
        { "The Grand Imperial Mall", { -2278, -1992, 35 }, 500, 100, 1.5 },
        { "The stadium", { -1375, -2123, 85 }, 700, 150, 1 },
        { "The dam", { 880, -2991, 195 }, 1000, 80, 2 },
    };

    std::span<const Place> Place::All() { return places; }
    std::span<const Sight> Sight::All() { return sights; }

    const Place& Place::Random(const Vec3& here, std::mt19937& random)
    {
        std::vector<const Place*> near, rest;
        for (auto& p : places)
            if (double metres = (p.at - here).Flat(); metres > 300) (metres < 2000 ? near : rest).push_back(&p);
        if (near.empty()) near.push_back(rest.empty() ? &places[0] : *std::ranges::min_element(rest, {}, [&](const Place* p) { return (p->at - here).Flat(); }));
        return *near[random() % near.size()];
    }
}
