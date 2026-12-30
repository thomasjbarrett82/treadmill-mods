#include <array>
#include <cstdlib>
#include <fstream>

#include "Core/Bundle.h"
#include "Core/DrawnRoads.h"
#include "Core/Guide.h"
#include "Core/Tours.h"
#include "TempFolder.h"
#include "Test.h"

using namespace WitcherRun;

static const std::atomic<bool> Never = false;

// --- a small land of our own -------------------------------------------------------------

/// Puts numbers one after another.
struct Out
{
    std::string data;
    template <class T>
    Out& Put(T value) { data.append(reinterpret_cast<const char*>(&value), sizeof value); return *this; }
};

static void WriteBundle(const std::filesystem::path& game, const std::string& name, const std::vector<std::pair<std::string, Out>>& files, size_t cut = 0)
{
    std::uint32_t size = std::uint32_t(files.size() * 0x130);
    Out list, body;
    for (auto& [file, content] : files)
    {
        std::string text = file;
        text.resize(0x110);
        list.data += text;
        list.Put(std::uint64_t(0x20 + size + body.data.size())).Put(std::uint32_t(content.data.size())).Put(std::uint32_t(content.data.size())).Put(0u).Put(0u).Put(0ull);
        body.data += content.data;
    }
    std::string all = "POTATO70" + std::string(8, '\0') + Out().Put(size).data + std::string(12, '\0') + list.data + body.data;
    if (cut) all.resize(all.size() * cut / 100);
    auto folder = game / "content" / "content0" / "bundles";
    std::filesystem::create_directories(folder);
    std::ofstream(folder / name, std::ios::binary) << all;
}

/// One tile of 125 m. Along its southern edge is a road. A wall from north to south leaves only the road free. In the north-west
/// is a bridge, 20 m above the ground, unless its net is put elsewhere.
void WriteLand(const std::filesystem::path& game, size_t cut = 0, float netNorth = 100, float netHeight = 24)
{
    constexpr int Side = 256;
    auto free = [](int x, int) { return x < 120 || x > 124; };
    Out ground, heights, paint, net;
    ground.Put<std::uint16_t>(6).Put<std::uint16_t>(Side);
    for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x += 4)
        {
            int four = 0;
            for (int i = 0; i < 4; i++) four |= (free(x + i, y) || y < 14 ? 0 : 1) << i * 2;
            ground.Put(std::uint8_t(four));
        }
    ground.data += "the real ones have more after that";
    for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++) heights.Put<std::uint16_t>(32768), paint.Put<std::uint16_t>(y < 12 ? 11 | 1 << 5 : 1 | 11 << 5);

    net.Put<std::uint16_t>(15).Put<std::uint8_t>(7).Put(1u).Put<std::uint16_t>(0).Put(3u).Put(3u);
    float line[] = { 5, 30, 60 };
    for (std::uint32_t i = 0; i < 3; i++)
    {
        net.Put<std::uint16_t>(0).Put(line[i]).Put(netNorth).Put(netHeight).Put<std::uint16_t>(0);
        std::vector<std::pair<std::uint32_t, std::uint32_t>> links;
        if (i == 0) links = { { 1, 0xFFFFFFFF } };
        if (i == 1) links = { { 0, 0xFFFFFFFF }, { 2, 0x14C823 } }; // a door
        net.Put(std::uint16_t(links.size()));
        for (auto [to, door] : links) net.Put(to).Put(door).Put<std::uint16_t>(0).Put<std::uint16_t>(100);
    }
    std::string folder = "levels\\Prolog_village\\", tile = folder + "terrain_tiles\\tile_8_x_8_res256.w2ter.";
    WriteBundle(game, "world_prolog_village_runtime.bundle", { { folder + "navi_cooked\\terrain_8x8.navtile", ground }, { folder + "navi_cooked\\instance_0a90.navgraph", net } }, cut);
    WriteBundle(game, "buffers.bundle", { { tile + "1.buffer", heights }, { tile + "2.buffer", paint } }, cut);
}

TEST("Reads the ground and the nets from the game's files and joins them")
{
    TempFolder game;
    WriteLand(game.path);
    auto map = WalkMap::Load(game.path, "prolog_village", Never);
    CHECK(map);
    int from = map->Nearest({ 20, 3, 4 }, 5), to = map->Nearest({ 100, 80, 4 }, 15, from);
    CHECK(from != WalkMap::None && to != WalkMap::None);
    CHECK(map->KindAt(from) == WalkMap::Kind::Road && map->KindAt(to) == WalkMap::Kind::Ground);
    BETWEEN(map->At(from).z, 3.9, 4.1);
    // From one field to the other only along the road.
    auto way = map->Find(map->Nearest({ 20, 90, 4 }, 15), to, true, Never);
    CHECK(!way.empty());
    for (size_t i = 1; i < way.size(); i++)
    {
        auto a = map->At(way[i - 1]), b = map->At(way[i]);
        if ((a.x < 59.5) != (b.x < 59.5)) CHECK(std::max(a.y, b.y) < 8);
    }
    CHECK(map->Find(from, to, true, std::atomic<bool>(true)).empty());
    // Along the road in the direction we face, and not back.
    auto ahead = map->Ahead(map->Nearest({ 30, 3, 4 }, 5), 90, 60, {});
    CHECK(map->At(ahead.back()).x > 80);
    CHECK(map->Nearest({ 200, 300, 0 }, 50) == WalkMap::None);
    // The bridge: its points are filled in, it does not touch the ground below, and the door is shut.
    int bridge = WalkMap::None, behind = WalkMap::None;
    for (int p = 0; p < map->Count(); p++)
        if (map->At(p).z > 20) (map->At(p).x < 50 ? bridge : behind) = p;
    CHECK(bridge != WalkMap::None && behind != WalkMap::None);
    EQUAL(5, map->Island(bridge));
    EQUAL(1, map->Island(behind));
    CHECK(!WalkMap::Load(game.path, "elsewhere", Never));
}

TEST("A net is a street only on a road or above the ground")
{
    using Kind = WalkMap::Kind;
    // The ground is 4 m high, and the road is in the south.
    for (auto [north, height, kind] : { std::tuple(100.f, 4.1f, Kind::Ground), { 3.f, 4.1f, Kind::Town }, { 100.f, 24.f, Kind::Town }, { 100.f, 4.8f, Kind::Town } })
    {
        TempFolder game;
        WriteLand(game.path, 0, north, height);
        auto map = WalkMap::Load(game.path, "prolog_village", Never);
        CHECK(map);
        int links = 0;
        for (int p = 0; p < map->Count(); p++)
            for (auto& step : map->From(p))
                if (map->KindAt(p) == Kind::Town && map->KindAt(step.to) == Kind::Town)
                {
                    links++;
                    CHECK(step.kind == kind);
                }
        CHECK(links > 0);
    }
}

TEST("Finds the roads in the game's drawing, and not what only looks like them")
{
    // Two tiles of 128 m beside each other, with half a metre to a point.
    constexpr int Size = 256;
    auto colour = [](double x, double y) -> std::array<int, 3> {
        constexpr std::array Field{ 110, 80, 50 }, Sand{ 175, 145, 110 }, Tree{ 40, 60, 30 }, Water{ 90, 140, 170 };
        auto within = [](double v, double middle, double wide) { return std::abs(v - middle) < wide / 2; };
        if (within(y, 100 + 6 * std::sin(x / 15), 4)) return Sand; // a winding road through both
        if (within(x, 40, 4) && within(y, 82, 14)) return Sand;    // too short
        if (within(y, 70, 4)) return Water;                        // a stream
        if (within(y, 50, 28)) { int fade = int(65 * (1 - std::abs(y - 50) / 14)); return { 110 + fade, 80 + fade, 50 + fade }; } // a cliff
        if (y < 30) return std::hypot(std::fmod(x, 9) - 4.5, std::fmod(y, 9) - 4.5) < 3.8 ? Tree : Sand; // a wood on pale ground
        return Field;
    };
    auto source = [&](int tx, int ty) -> std::optional<DrawnTile> {
        if (ty != 0) return std::nullopt;
        DrawnTile tile{ Size, Size, {} };
        for (int j = 0; j < Size; j++)
            for (int i = 0; i < Size; i++)
                for (int part : colour(tx * 128 + (i + 0.5) / 2, 128 - (j + 0.5) / 2)) tile.rgb += char(part);
        return tile;
    };
    DrawnRoads roads({ { 0, 0 }, { 1, 0 }, { 0, 1 } }, source, 2, 128, Never);
    auto road = [&](double x, double y) { return roads.Road(x / 256, y / 256); };
    for (double x = 6; x < 250; x += 1) CHECK(road(x, 100 + 6 * std::sin(x / 15)));
    int wrong = 0;
    for (double x = 1; x < 256; x += 2)
        for (double y = 1; y < 90; y += 2) wrong += road(x, y);
    EQUAL(0, wrong);
    CHECK(roads.Drawn(0.2, 0.2) && !roads.Drawn(0.2, 0.7));
    CHECK(!DrawnRoads().Road(0.5, 0.5) && !DrawnRoads().Drawn(0.5, 0.5));
    CHECK(!DrawnRoads({}, source, 2, 128, Never).Road(0.5, 0.5));
    CHECK(!DrawnRoads({ { 0, 0 } }, source, 2, 128, std::atomic<bool>(true)).Road(0.2, 0.4));
}

TEST("Survives damaged and missing files")
{
    CHECK(!WalkMap::Load("Z:/missing", "novigrad", Never));
    for (size_t part = 1; part < 100; part += 7)
    {
        TempFolder game;
        WriteLand(game.path, part);
        WalkMap::Load(game.path, "prolog_village", Never); // whatever comes out
    }
    // Any single wrong byte in the list of files and in the net.
    TempFolder game;
    WriteLand(game.path);
    auto file = game / "content" / "content0" / "bundles" / "world_prolog_village_runtime.bundle";
    auto good = *Files::Read(file);
    auto check = [&](size_t i) {
        auto bad = good;
        bad[i] = static_cast<char>(-1);
        std::ofstream(file, std::ios::binary) << bad;
        WalkMap::Load(game.path, "prolog_village", Never);
    };
    for (size_t i = 0; i < 0x20; i += 3) check(i);
    for (size_t entry : { 0x20, 0x150 })
        for (size_t i = 0x110; i < 0x130; i++) check(entry + i);
    for (size_t i = good.size() - 130; i < good.size(); i += 2) check(i);
}

TEST("Follows a route in order where it passes the same place twice")
{
    Route route({ { 0, 0, 0 }, { 200, 0, 0 }, { 200, 10, 0 }, { 0, 10, 0 }, { 0, 1, 0 }, { 200, 1, 0 } });
    for (int x = 0; x <= 100; x += 5) route.Update({ float(x), 0, 0 });
    BETWEEN(route.Progress(), 99, 101);
    route.Update({ 100, 12, 0 });
    BETWEEN(route.OffRoute(), 11, 13);
    EQUAL(size_t(3), route.After(115).size() - 1);
    BETWEEN(route.PointAt(1e9).x, 199, 201);
}

TEST("Makes courses between the places that one can walk to")
{
    // A road of 12 km with a place every 900 m, and an island.
    std::vector<Vec3> points;
    std::vector<WalkMap::Kind> kinds;
    std::vector<WalkMap::Edge> edges;
    std::vector<Place> places;
    for (int i = 0; i <= 1200; i++)
    {
        points.push_back({ float(i * 10), 0, 0 }), kinds.push_back(WalkMap::Kind::Road);
        if (i) edges.push_back({ i - 1, i, WalkMap::Kind::Road });
        if (i % 90 == 0) places.push_back({ std::format("Sign {:02}", i / 90), points.back() });
    }
    int first = int(points.size());
    for (int i = 0; i < 60; i++)
    {
        points.push_back({ float(i * 10), 600, 0 }), kinds.push_back(WalkMap::Kind::Road);
        if (i) edges.push_back({ first + i - 1, first + i, WalkMap::Kind::Road });
    }
    places.push_back({ "Island", { 300, 600, 0 } });
    auto map = WalkMap::Build(points, kinds, edges);
    auto tours = Tours("novigrad", places, *map, Never);
    CHECK(tours.size() >= 9);
    std::set<std::string> names;
    for (auto& t : tours)
    {
        CHECK(names.insert(t.name).second && t.world == "novigrad" && t.forRunning && t.description.find(" km along the roads") != std::string::npos);
        CHECK(t.name.find("Island") == std::string::npos && t.description.find("Island") == std::string::npos);
        double gone = 0;
        for (int i = 0; i < int(t.points.size()); i++) gone += (t.points[size_t(i)].at - t.StartFor(i)).Flat();
        double wanted = *Text::Number(t.name.substr(0, t.name.find(' '))) * 1000;
        BETWEEN(gone, wanted * 0.8, wanted * 1.3);
    }
    // Always the same ones, so that progress can be kept.
    auto again = Tours("novigrad", places, *map, Never);
    CHECK(std::ranges::equal(tours, again, {}, &Course::name, &Course::name));
    CHECK(Tours("novigrad", {}, *map, Never).empty());
}

// --- the real thing ------------------------------------------------------------------

std::filesystem::path RealGame()
{
    char* text = nullptr;
    size_t length;
    _dupenv_s(&text, &length, "WITCHER3_DIR");
    std::filesystem::path folder = text ? text : "C:/Program Files (x86)/Steam/steamapps/common/The Witcher 3";
    free(text);
    return folder;
}

std::shared_ptr<const WalkMap> RealMap(const std::string& world)
{
    static std::map<std::string, std::shared_ptr<const WalkMap>> maps;
    auto& map = maps[world];
    if (!map) map = WalkMap::Load(RealGame(), world, Never);
    CHECK(map);
    return map;
}
#define NEEDS_GAME if (!std::filesystem::exists(RealGame() / "bin/x64_dx12/witcher3.exe")) SKIP("set WITCHER3_DIR to the game's folder")

TEST("Reads every land, and its roads hang together")
{
    NEEDS_GAME;
    std::string wrong;
    for (auto [world, least] : { std::pair("prolog_village", 0.75), { "novigrad", 0.75 }, { "skellige", 0.35 }, { "kaer_morhen", 0.5 }, { "bob", 0.75 } })
    {
        auto map = RealMap(world);
        int roads = 0;
        std::map<int, int> parts; // by size
        for (int p = 0; p < map->Count(); p++)
            if (map->KindAt(p) == WalkMap::Kind::Road) roads++, parts[map->Island(p)]++;
        double share = double(parts.rbegin()->second) / roads;
        if (roads < 1000 || share < least) wrong += std::format("{}: {} on roads, {:.0f}% together; ", world, roads, share * 100);
    }
    EQUAL("", wrong);
}

TEST("Long ways keep to the roads")
{
    NEEDS_GAME;
    for (auto world : { "prolog_village", "novigrad", "bob" })
    {
        auto map = RealMap(world);
        std::mt19937 random(3);
        double all = 0, ground = 0;
        for (int found = 0; found < 60;)
        {
            int a = int(random() % unsigned(map->Count())), b = int(random() % unsigned(map->Count()));
            double metres = (map->At(a) - map->At(b)).Flat();
            if (map->KindAt(a) != WalkMap::Kind::Road || map->KindAt(b) != WalkMap::Kind::Road || !map->Connected(a, b) || metres < 500 || metres > 2500) continue;
            found++;
            auto way = map->Find(a, b, true, Never);
            CHECK(!way.empty());
            for (size_t i = 1; i < way.size(); i++)
            {
                double length = (map->At(way[i]) - map->At(way[i - 1])).Length();
                CHECK(length < 40);
                all += length;
                if (std::max(map->KindAt(way[i]), map->KindAt(way[i - 1])) == WalkMap::Kind::Ground) ground += length;
            }
        }
        if (ground / all > 0.2) FAIL(std::format("{}: {:.0f}% through fields", world, 100 * ground / all));
    }
}

TEST("Stays on the road where it once left it")
{
    NEEDS_GAME;
    auto map = RealMap("bob");
    // How near the way from one place to the other comes to a third.
    auto nearest = [&](const Vec3& from, const Vec3& to, const Vec3& place) {
        int a = map->Nearest(from, 20), b = map->Nearest(to, 20);
        CHECK(a != WalkMap::None && b != WalkMap::None);
        double best = 1e9;
        for (int p : map->Find(a, b, true, Never)) best = std::min(best, double((map->At(p) - place).Flat()));
        return best;
    };
    // From the castle to the signpost by the winding path, not down through the wood.
    CHECK(nearest({ 846, -565, 56 }, { 1109, -764, 40 }, { 1045, -651, 50 }) > 25);
    // On the road past the estate, which has no road paint, and over the bridge. The way has a point every few metres.
    Vec3 east{ 870, -1100, 4 }, west{ 665, -1105, 9 };
    for (Vec3 road : { Vec3{ 722, -1110, 9 }, { 780, -1094, 5 }, { 818, -1105, 2 } }) CHECK(nearest(east, west, road) < 5);
}

TEST("The guide follows the road without a destination")
{
    NEEDS_GAME;
    auto map = RealMap("prolog_village");
    int start = 0;
    while (map->KindAt(start) != WalkMap::Kind::Road || map->Island(start) < 10000) start++;
    Guide guide;
    guide.Prepare([map](const std::atomic<bool>&) { return map; });
    Vec3 at = map->At(start);
    double heading = 0, walked = 0;
    for (int frame = 0; walked < 3000; frame++)
    {
        auto aim = guide.Next(at, heading, std::nullopt, true, WalkOn::Roads, 5);
        if (!aim) { if (frame > 30000) FAIL(guide.Problem()); std::this_thread::sleep_for(std::chrono::milliseconds(5)); continue; }
        Vec3 d = *aim - at;
        heading = Angle::Of(d.x, d.y);
        at = at + d * float(5 / 30.0 / std::max(d.Flat(), 1.0));
        walked += 5 / 30.0;
        if (frame % 200 == 0) std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }
    CHECK((at - map->At(start)).Flat() > 100);
}
