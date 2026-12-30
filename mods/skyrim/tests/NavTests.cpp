#include <cstdlib>
#include <map>
#include <random>
#include <thread>

#include "Core/Course.h"
#include "Core/Guide.h"
#include "Core/Places.h"
#include "Plugins.h"
#include "TempFolder.h"
#include "Test.h"

using namespace SkyRun;

static const std::atomic<bool> Never = false;

TEST("Reads meshes, joins them, and lets later plugins change them")
{
    TempFolder folder;
    Grid west{ 10, 0 }, east{ 10, 1000 };
    west.right = 0x101, east.left = 0x100;
    Files::Write(folder / "Base.esm", Plugin({}, 0x3C, west.Navm(0x100, 0x3C, false) + east.Navm(0x101, 0x3C, true)) + "GRUP");
    WorldId world{ "base.ESM", 0x3C };
    auto map = NavMap::Load({ folder / "Base.esm" }, world, Never);
    CHECK(map);
    EQUAL(400, map->Count());
    int a = map->Nearest({ 50, 50, 0 }, 5, false), b = map->Nearest({ 1950, 950, 0 }, 5, false, a);
    CHECK(a != NavMap::None && b != NavMap::None);
    auto way = map->Find(a, b, true, Never);
    CHECK(!way.empty() && way.front() == a && way.back() == b);
    auto line = map->Line(way, { 50, 50, 0 }, { 1950, 950, 0 });
    BETWEEN(Route(line).Remaining(), 2102, 2300); // nothing in the way: nearly straight there

    CHECK(!NavMap::Load({ folder / "Base.esm" }, { "Base.esm", 0x3D }, Never)); // another world
    CHECK(!NavMap::Load({ folder / "Missing.esm" }, world, Never));
    std::atomic<bool> cancel = true;
    CHECK(!NavMap::Load({ folder / "Base.esm" }, world, cancel));

    // A patch with a wall in the east, with a gap at the top. Its own number for the world is the same, as Base is its first master.
    Grid wall{ 10, 1000, [](int x, int y) { return x == 5 && y < 9 ? -1 : 0; }, 0x100 };
    Files::Write(folder / "Patch.esp", Plugin({ "Base.esm" }, 0x3C, wall.Navm(0x101, 0x3C, true)));
    auto patched = NavMap::Load({ folder / "Base.esm", folder / "Patch.esp" }, world, Never);
    CHECK(patched);
    a = patched->Nearest({ 1050, 50, 0 }, 5, false), b = patched->Nearest({ 1950, 50, 0 }, 5, false, a);
    line = patched->Line(patched->Find(a, b, true, Never), { 1050, 50, 0 }, { 1950, 50, 0 });
    BETWEEN(Route(line).Remaining(), 1900, 2400); // up, over and down
    for (auto& p : line) CHECK(!(p.x > 1501 && p.x < 1599 && p.y < 900));

    // A plugin with a master of its own means its own mesh by the same number.
    Files::Write(folder / "Other.esp", Plugin({ "Base.esm" }, 0x3C, wall.Navm(0x01000101, 0x3C, false)));
    EQUAL(600, NavMap::Load({ folder / "Base.esm", folder / "Other.esp" }, world, Never)->Count());
}

TEST("Survives damaged plugins")
{
    TempFolder folder;
    std::string good = Plugin({}, 0x3C, Grid{ 6, 0 }.Navm(0x100, 0x3C, false) + Grid{ 6, 0 }.Navm(0x101, 0x3C, true));
    std::mt19937 random(1);
    for (int i = 0; i < 300; i++)
    {
        std::string bad = good;
        if (i % 3 == 0) bad.resize(random() % bad.size());
        else for (int k = 0; k < 5; k++) bad[i % 3 == 1 ? random() % 400 : random() % bad.size()] = char(random());
        Files::Write(folder / "Bad.esm", bad);
        if (auto map = NavMap::Load({ folder / "Bad.esm" }, { "Bad.esm", 0x3C }, Never))
            for (int t = 0; t < map->Count(); t += 7) map->Find(0, t, true, Never);
    }
}

static std::shared_ptr<const NavMap> Tiles(Grid grid)
{
    TempFolder folder;
    Files::Write(folder / "A.esm", Plugin({}, 0x3C, grid.Navm(0x100, 0x3C, true)));
    return NavMap::Load({ folder / "A.esm" }, { "A.esm", 0x3C }, Never);
}

TEST("Prefers the road unless told otherwise")
{
    // A road up the left side, along the top and down the right.
    auto map = Tiles({ 20, 0, [](int x, int y) { return x == 0 || y == 6 || x == 19 ? NavMap::Road : 0; } });
    int a = map->Nearest({ 50, 50, 0 }, 5, false), b = map->Nearest({ 1950, 50, 0 }, 5, false);
    auto top = [&](bool roads) {
        float y = 0;
        for (auto& p : map->Line(map->Find(a, b, roads, Never), { 50, 50, 0 }, { 1950, 50, 0 })) y = std::max(y, p.y);
        return y;
    };
    CHECK(top(true) > 600 && top(false) < 100);
}

TEST("Carries on along the road in the direction it faces, then somewhere new")
{
    auto map = Tiles({ 100, 0, [](int x, int y) { return y == 50 || x == 50 ? NavMap::Road : 0; } }); // a crossroads
    auto end = [&](double heading, const std::set<int>& been) { return map->Centre(map->Ahead(map->Nearest({ 5050, 4050, 0 }, 5, true), heading, 40, been).back()); };
    CHECK(end(0, {}).y > 6000);
    CHECK(end(180, {}).y < 2000);
    auto north = map->Ahead(map->Nearest({ 5050, 4050, 0 }, 5, true), 0, 40, {});
    CHECK(std::abs(end(0, { north.begin() + 40, north.end() }).x - 5050) > 500); // left or right
    CHECK(end(0, {}).x > 5000 && end(0, {}).x < 5100);
}

TEST("Follows a route in order where it passes the same place twice")
{
    float m = float(UnitsPerMetre);
    Route route({ { 0, 0, 0 }, { 200 * m, 0, 0 }, { 200 * m, 10 * m, 0 }, { 0, 10 * m, 0 }, { 0, 1 * m, 0 }, { 200 * m, 1 * m, 0 } });
    for (int x = 0; x <= 100; x += 5) route.Update({ x * m, 0, 0 });
    BETWEEN(route.Progress() / UnitsPerMetre, 99, 101);
    route.Update({ 100 * m, 12 * m, 0 });
    BETWEEN(route.OffRoute() / UnitsPerMetre, 11, 13);
    EQUAL(size_t(3), route.After(110 * UnitsPerMetre).size() - 1);
    BETWEEN(route.PointAt(1e9).x / m, 199, 201);
}

// --- the real thing ------------------------------------------------------------------

static std::filesystem::path Game()
{
    char* text = nullptr;
    size_t length;
    _dupenv_s(&text, &length, "SKYRIM_DIR");
    std::filesystem::path folder = text ? text : "C:/Program Files (x86)/Steam/steamapps/common/Skyrim Special Edition";
    free(text);
    return folder / "Data" / "Skyrim.esm";
}

static std::shared_ptr<const NavMap> Skyrim()
{
    static auto map = NavMap::Load({ Game() }, { "Skyrim.esm", Tamriel }, Never);
    return map;
}
#define NEEDS_GAME if (!std::filesystem::exists(Game())) SKIP("set SKYRIM_DIR to the game's folder")

TEST("Every course can be walked, mostly on roads, and is as long as it says")
{
    NEEDS_GAME;
    auto map = Skyrim();
    CHECK(map && map->Count() > 2000000);
    std::string wrong;
    for (auto& course : Course::Load({ COURSES }))
    {
        Vec3 at = course.start;
        double all = 0, road = 0;
        for (auto& p : course.points)
        {
            int from = map->Nearest(at, 5, false), to = map->Nearest(p.at, 5, false, from);
            CHECK(from != NavMap::None && to != NavMap::None);
            auto way = map->Find(from, to, true, Never);
            CHECK(!way.empty());
            double length = Route(map->Line(way, at, p.at)).Remaining();
            all += length, road += length * double(std::ranges::count_if(way, [&](int t) { return map->IsRoad(t); })) / double(way.size());
            at = p.at;
        }
        double miles = all / UnitsPerMetre / 1609.344, says = *Text::Number(course.description.substr(0, course.description.find(' ')));
        std::cout << std::format("    {:<26} {:.2f} mi, {:.0f}% road\n", course.name, miles, 100 * road / all);
        if (std::abs(miles - says) > 0.06 || road / all < 0.8) wrong += course.name + ", ";
    }
    EQUAL("", wrong);
}

TEST("One can stand at every place")
{
    NEEDS_GAME;
    std::map<std::uint32_t, std::shared_ptr<const NavMap>> maps{ { Tamriel, Skyrim() } };
    for (auto& place : Place::All())
    {
        auto& map = maps[place.world];
        if (!map) map = NavMap::Load({ Game() }, { "Skyrim.esm", place.world }, Never);
        CHECK(map);
        if (map->Nearest(place.at, 1, false) == NavMap::None) FAIL(place.name);
    }
}

TEST("The guide leads a walker from Riverwood to Whiterun")
{
    NEEDS_GAME;
    auto course = Course::Load({ COURSES });
    auto& c = *std::ranges::find(course, "Riverwood to Whiterun", &Course::name);
    Guide guide;
    int maps = 0;
    guide.EnterWorld({ "Skyrim.esm", Tamriel }, [&] { maps++; return std::vector{ Game() }; });
    guide.EnterWorld({ "Skyrim.esm", Tamriel }, [&] { maps++; return std::vector{ Game() }; });
    EQUAL(1, maps);
    Vec3 at = c.start, goal = c.points.back().at;
    double heading = 0, walked = 0;
    for (int frame = 0; (at - goal).Flat() > 8 * UnitsPerMetre; frame++)
    {
        auto aim = guide.Next(at, heading, goal, true, WalkOn::Roads, 5);
        if (!aim) { CHECK(walked == 0 && frame < 3000); std::this_thread::sleep_for(std::chrono::milliseconds(10)); continue; }
        Vec3 d = *aim - at;
        CHECK(d.Flat() > 1);
        float step = float(5 * UnitsPerMetre / 30 / d.Flat());
        at = at + d * step;
        walked += 5 / 30.0;
        CHECK(walked < 1500);
        BETWEEN(double(guide.Path(10).size()), 2, 100);
        // Always on something walkable, and never far from the edge of a mesh.
        if (int(walked * 6) % 30 == 0) CHECK(Skyrim()->Nearest(at, 2, false) != NavMap::None);
    }
    BETWEEN(walked, 700, 1000);

    // Without a destination it follows the road and does not stop at the end of what it planned.
    walked = 0;
    for (int frame = 0; walked < 3000; frame++)
    {
        auto aim = guide.Next(at, heading, std::nullopt, true, WalkOn::Roads, 5);
        if (!aim) { if (frame > 30000) FAIL(guide.Problem()); std::this_thread::sleep_for(std::chrono::milliseconds(5)); continue; }
        Vec3 d = *aim - at;
        heading = Angle::Of(d.x, d.y);
        at = at + d * float(5 * UnitsPerMetre / 30 / std::max(d.Flat(), 1.0));
        walked += 5 / 30.0;
        if (frame % 200 == 0) std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }
}
