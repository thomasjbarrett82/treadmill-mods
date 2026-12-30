#include "City.h"
#include "Core/Places.h"
#include "Page.h"

using namespace CyberRun;
using namespace CourseBuilder;

static const std::atomic<bool> Never = false;

// In MapTests.cpp
std::filesystem::path RealGame();
#define NEEDS_GAME if (!std::filesystem::exists(RealGame() / "bin/x64/Cyberpunk2077.exe")) SKIP("set CYBERPUNK_DIR to the game's folder")

std::shared_ptr<const WalkMap> CourseBuilder::TwoRoads()
{
    std::vector<WalkMap::Lane> lanes(2);
    for (int i = 0; i < 2; i++) lanes[size_t(i)] = { WalkMap::Pavement, { { 0, i * 500.f, 0 }, { 500, i * 500.f, 0 }, { 1000, i * 500.f, 50 } }, {} };
    return WalkMap::Build(lanes);
}

TEST("A waypoint can be on any of the streets above each other")
{
    std::vector<WalkMap::Lane> lanes(3);
    lanes[0] = { WalkMap::Pavement, { { 0, 0, 0 }, { 400, 0, 0 } }, {} };
    lanes[1] = { WalkMap::Pavement, { { 0, 3, 12 }, { 400, 3, 12 } }, {} };
    lanes[2] = { WalkMap::Pavement, { { 400, 0, 0 }, { 500, 0, 6 }, { 400, 3, 12 } }, {} }; // the way up
    FlatWorld world(WalkMap::Build(lanes));
    auto levels = Levels(*world.map, { 100, 0, 0 }, Vec3{ 0, 0, 0 });
    EQUAL(size_t(2), levels.size());
    CHECK(levels[0].z == 0 && levels[1].z == 12);
    CHECK(Snap(world, 100, 0, false, std::nullopt, 14)->at.z == 12 && Snap(world, 100, 3, false, std::nullopt, 1)->at.z == 0);
    CHECK(Snap(world, 100, 1, true, std::nullopt, 14)->at.z == 12 && Snap(world, 100, 0, false, std::nullopt)->at.z == 0);
}

TEST("Knows whether something is in a box that is turned")
{
    float half = std::sqrt(0.5f);
    City::Box box{ { 100, 0, 10 }, { 20, 2, 10 }, { Vec3{ half, half, 0 }, Vec3{ -half, half, 0 }, Vec3{ 0, 0, 1 } } };
    CHECK(box.Has({ 110, 10, 1 }) && !box.Has({ 110, -10, 1 }) && !box.Has({ 110, 10, 21 }));
}

TEST("A damaged model is no model")
{
    CHECK(City::Model::Read({}).sides.empty() && City::District::All()[0].Read({}).empty());
    CHECK(City::Model::Read({ { 1, 2, 3 } }).sides.empty() && City::District::All()[0].Read({ std::vector<std::uint8_t>(500, 0xFF), {} }).empty());
    NEEDS_GAME;
    auto file = Archives(RealGame()).ReadAll("base\\entities\\cameras\\3dmap\\3dmap_water.mesh");
    CHECK(file.size() > 1 && !City::Model::Read(file).sides.empty());
    for (size_t part = 0; part < 2; part++)
        for (size_t i = 0; i < file[part].size(); i += 3)
        {
            auto bad = file;
            bad[part][i] = 0xFF;
            City::Model::Read(bad);
            bad[part].resize(i);
            City::Model::Read(bad);
        }
    auto& district = City::District::All()[0];
    file = Archives(RealGame()).ReadAll("base\\fx\\textures\\3dmap\\static\\watson_data.xbm");
    CHECK(district.Read(file).size() > 1000);
    for (size_t i = 0; i < file[0].size(); i++)
    {
        auto bad = file;
        bad[0][i] = 0xFF;
        district.Read(bad);
    }
    file[1].resize(file[1].size() / 2);
    CHECK(district.Read(file).empty());
}

TEST("The city's map fits the streets that people walk on")
{
    NEEDS_GAME;
    Archives archives(RealGame());
    auto map = WalkMap::Load(archives, Never);
    auto city = City::Load(archives, map, Never);
    CHECK(map && city);
    // Nearly all lanes for cars are on its roads, and most pavements are not in its buildings, which are drawn without their passages.
    int cars = 0, road = 0, pavements = 0, blocked = 0, ground = 0;
    auto plain = City::Load(archives, nullptr, Never);
    std::map<std::pair<int, int>, Image> tiles;
    for (int p = 0; p < map->Count(); p += 97)
    {
        auto& at = map->At(p);
        if (std::abs(at.x) > 3000 || std::abs(at.y) > 3000) continue;
        if (map->KindAt(p) < WalkMap::Kind::Road)
        {
            pavements++, blocked += city->Blocked(at, at);
            if (auto h = city->Height(at)) ground += std::abs(*h - at.z) < 40;
            continue;
        }
        double side = City::Reach * 2 / City::Tiles, x = (at.x + City::Reach) / side, y = (at.y + City::Reach) / side;
        auto& tile = tiles[{ int(x), int(y) }];
        if (tile.rgb.empty()) tile = plain->Tile(int(x), int(y), 256);
        size_t i = (size_t((1 - (y - int(y))) * 255) * 256 + size_t((x - int(x)) * 255)) * 3;
        auto c = [&](size_t k) { return int(static_cast<unsigned char>(tile.rgb[i + k])); };
        // Grey, and darker than any roof.
        cars++, road += std::abs(c(0) - c(2)) < 16 && c(1) < 125;
    }
    std::cout << std::format("    {} of {} car lanes on roads, {} of {} pavements in buildings, {} near the ground\n", road, cars, blocked, pavements, ground);
    CHECK(cars > 500 && road > cars * 0.7 && pavements > 1000 && blocked < pavements * 0.3 && ground > pavements * 0.8);
}

TEST("Shows the city and plans a course in it")
{
    NEEDS_GAME;
    Page page(OpenGame(RealGame(), {}));
    for (auto& file : std::filesystem::directory_iterator(COURSES)) std::filesystem::copy(file, page.folder.path);
    auto city = page.Wait("world/night_city");
    CHECK(city["state"] == "ready" && city["places"].size() == Place::All().size());
    CHECK(page.Ask("picture/city/night_city").body.starts_with("\x89PNG") && page.Ask("tile/city/night_city/28/34").body.starts_with("\x89PNG"));
    // The mod's courses are there to copy, and each can be walked as it is.
    CHECK(page.Good("courses")["courses"].empty());
    auto tours = page.Wait("tours/night_city")["courses"];
    EQUAL(size_t(14), tours.size());
    for (auto& tour : tours)
    {
        auto plan = page.Good("plan", tour);
        for (auto& leg : plan["legs"]) EQUAL("", leg["problem"].get<std::string>());
        double says = *Text::Number(tour["description"].get<std::string>().substr(0, tour["description"].get<std::string>().find(' ')));
        BETWEEN(plan["metres"].get<double>() / 1609.344, says - 0.15, says + 0.15);
    }
    auto mine = tours[0];
    mine["name"] = "My own";
    page.Good("save", { { "id", "" }, { "course", mine } });
    EQUAL(size_t(1), page.Good("courses")["courses"].size());
}
