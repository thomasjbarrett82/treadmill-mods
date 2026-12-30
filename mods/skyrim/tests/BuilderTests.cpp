#include <array>
#include <cstdlib>
#include <random>

#include "Core/Places.h"
#include "LoadOrder.h"
#include "Page.h"
#include "Plugins.h"
#include "Terrain.h"

using namespace CourseBuilder;

static const std::atomic<bool> Go = false;

/// In metres: a strip along each road, two triangles every 5 m.
std::shared_ptr<const WalkMap> CourseBuilder::TwoRoads()
{
    TempFolder folder;
    std::string meshes;
    for (int road = 0; road < 2; road++)
    {
        constexpr int Parts = 200;
        std::string corners, triangles;
        auto z = [](int i) { return float(std::max(0, i - Parts / 2) * 0.5 * Scale); };
        for (int i = 0; i <= Parts; i++)
            for (float y : { -1.f, 1.f }) corners += Raw(float(i * 5 * Scale)) + Raw(float((road * 500 + y) * Scale)) + Raw(z(i));
        for (int i = 0; i < Parts; i++)
        {
            auto triangle = [&](int a, int b, int c, int x, int y, int next) {
                for (int corner : { a, b, c }) triangles += Raw(std::uint16_t(i * 2 + corner));
                for (int n : { x, y, next }) triangles += Raw(std::int16_t(n));
                triangles += Raw(NavMap::Road) + Raw(std::uint16_t(0));
            };
            triangle(0, 2, 3, -1, i + 1 < Parts ? i * 2 + 3 : -1, i * 2 + 1);
            triangle(0, 3, 1, i * 2, -1, i ? i * 2 - 2 : -1);
        }
        std::string data = Raw(12u) + Raw(0u) + Raw(Tamriel) + Raw(0u) + Raw(std::uint32_t(Parts * 2 + 2)) + corners + Raw(std::uint32_t(Parts * 2)) + triangles + Raw(0u);
        meshes += Record("NAVM", 0, 0x100 + std::uint32_t(road), Sub("NVNM", data));
    }
    Files::Write(folder / "A.esm", Plugin({}, Tamriel, meshes));
    auto nav = NavMap::Load({ folder / "A.esm" }, { "A.esm", Tamriel }, Go);
    return nav ? std::make_shared<const WalkMap>(nav) : nullptr;
}

/// A cell with a slope that rises 8 units a point to the east, from this height in units.
static std::string Square(int x, int y, float height, std::uint8_t flags, const std::string& more, bool compressed)
{
    std::string steps;
    for (int row = 0; row < 33; row++)
        for (int i = 0; i < 33; i++) steps += char(i ? 1 : 0);
    std::string land = Sub("VHGT", Raw(height / 8) + steps + std::string(3, '\0'));
    if (compressed)
    {
        uLongf size = compressBound(uLong(land.size()));
        std::string packed(size, '\0');
        compress(reinterpret_cast<Bytef*>(packed.data()), &size, reinterpret_cast<const Bytef*>(land.data()), uLong(land.size()));
        land = Raw(std::uint32_t(land.size())) + packed.substr(0, size);
    }
    return Record("CELL", 0, 0x200, Sub("DATA", Raw(std::uint16_t(flags))) + Sub("XCLC", Raw(x) + Raw(y) + Raw(0u)) + more) + Group(0x200, 6, Group(0x200, 9, Record("LAND", compressed ? 0x40000 : 0, 0x201, land)));
}

static std::array<int, 3> Pixel(const Image& image, int x, int y)
{
    auto at = reinterpret_cast<const std::uint8_t*>(image.rgb.data()) + (y * image.width + x) * 3;
    return { at[0], at[1], at[2] };
}

TEST("Reads the ground, its water, and what later plugins change")
{
    TempFolder folder;
    auto floor = Grid{ 30, 0, [](int, int y) { return y == 15 ? int(NavMap::Road) : 0; } }.Navm(0x100, Tamriel, true);
    Files::Write(folder / "Skyrim.esm", Plugin({}, Tamriel, floor + Square(0, 0, 800, 0, "", false) + Square(1, 0, 800, 2, Sub("XCLW", Raw(5000.f)), true) + Square(500, 0, 0, 0, "", false)));
    Files::Write(folder / "Patch.esp", Plugin({ "Skyrim.esm" }, Tamriel, Square(1, 0, 1600, 2, Sub("XCLW", Raw(5000.f)), true)));
    Files::Write(folder / "Other.esp", Plugin({ "Skyrim.esm" }, 0x01000000 | Tamriel, Square(0, 0, 9000, 0, "", false))); // another world
    std::vector<std::filesystem::path> plugins{ folder / "Skyrim.esm", folder / "Patch.esp", folder / "Other.esp", folder / "Missing.esp" };
    auto nav = NavMap::Load(plugins, { "Skyrim.esm", Tamriel }, Go);
    auto terrain = Terrain::Load(plugins, nav, Go);
    CHECK(terrain);
    BETWEEN(terrain->Height(0, 10).value_or(0) * Scale, 799, 801);
    BETWEEN(terrain->Height(1024 / Scale, 10).value_or(0) * Scale, 863, 865);
    BETWEEN(terrain->Height(5120 / Scale, 10).value_or(0) * Scale, 1663, 1665);
    CHECK(!terrain->Height(-100, 10) && !terrain->Height(1e6, 0));

    auto tile = terrain->Tile(Terrain::Tiles / 2, Terrain::Tiles / 2, 512); // 32 units a pixel
    auto road = Pixel(tile, 1500 / 32, 511 - 1550 / 32), grass = Pixel(tile, 1500 / 32, 511 - 3500 / 32), sea = Pixel(tile, 6000 / 32, 511 - 1550 / 32);
    CHECK((road == std::array{ 233, 214, 165 }) && grass[1] > grass[2] && sea[2] > sea[0]);
    CHECK(terrain->Picture().width == 4096);
    CHECK(!Terrain::Load({ folder / "Missing.esp" }, nav, Go));

    std::string good = *Files::Read(folder / "Skyrim.esm");
    std::mt19937 random(1);
    for (int i = 0; i < 30; i++)
    {
        auto bad = good;
        if (i % 2) bad.resize(random() % bad.size());
        else for (int k = 0; k < 5; k++) bad[bad.size() - 1 - random() % 6000] = char(random());
        Files::Write(folder / "Skyrim.esm", bad);
        (void)Terrain::Load(plugins, nav, Go);
    }
}

TEST("Knows which plugins the game loads, and in which order")
{
    TempFolder game;
    auto header = [](std::uint32_t flags) { return Record("TES4", flags, 0, ""); };
    for (auto name : { "Skyrim.esm", "Update.esm", "cc.esl", "Late.esm", "Off.esp" }) Files::Write(game / "Data" / name, header(0));
    Files::Write(game / "Data" / "Early.esp", header(0));
    Files::Write(game / "Data" / "Master.esp", header(1));
    Files::Write(game / "Skyrim.ccc", "cc.esl\r\nNotBought.esl\r\n");
    Files::Write(game / "Plugins.txt", "# a note\r\n*Early.esp\r\nOff.esp\r\n*Master.esp\r\n*late.esm\r\n*skyrim.esm\r\n*..\\Off.esp\r\n");
    std::string order;
    for (auto& p : LoadOrder(game.path, game / "Plugins.txt")) order += Text::Lower(Text::Utf8(p.filename())) + " ";
    EQUAL("skyrim.esm update.esm cc.esl master.esp late.esm early.esp ", order);
}

TEST("Keeps courses in the game's units, and shows them in metres")
{
    Page page([] { Game g; g.worlds = { { "here", "Here" } }; g.load = [](auto&, auto&) { return std::make_shared<FlatWorld>(TwoRoads()); }; return g; }());
    Json course = { { "name", "Along" }, { "world", "here" }, { "start", { 10, 0, 0 } }, { "points", { { { "at", { 100, 0, 0 } }, { "routed", true }, { "range", 30 } } } } };
    auto id = page.Good("save", { { "id", "" }, { "course", course } })["id"].get<std::string>();
    auto saved = Course::Parse(*Files::Read(page.folder.path / id));
    CHECK(saved);
    BETWEEN(saved->points[0].at.x, 6999, 7000);
    EQUAL(30.0, saved->points[0].range);
    EQUAL(100.0, page.Good("courses")["courses"][0]["course"]["points"][0]["at"][0].get<double>());
}

// --- the real thing --------------------------------------------------------------------

TEST("Shows Skyrim, and plans every course on it")
{
    char* text = nullptr;
    size_t length = 0;
    _dupenv_s(&text, &length, "SKYRIM_DIR");
    std::filesystem::path game = text ? text : "C:/Program Files (x86)/Steam/steamapps/common/Skyrim Special Edition";
    free(text);
    if (!std::filesystem::exists(game / "Data" / "Skyrim.esm")) SKIP("set SKYRIM_DIR to the game's folder");
    TempFolder documents;
    auto world = OpenGame(game, documents.path).load("tamriel", Go);
    CHECK(world && world->signs.size() > 40);
    CHECK(world->Picture("map").starts_with("\x89PNG") && world->Tile("map", 16, 16).starts_with("\x89PNG"));
    std::string wrong;
    for (auto& p : Place::All())
        if (p.world == Tamriel && p.name != "College of Winterhold") // which stands on a pillar
        {
            auto ground = world->Height(Metres(p.at));
            if (!ground || std::abs(*ground - Metres(p.at).z) > 25) wrong += std::format(" {} ({:.0f}, {:.0f})", p.name, Metres(p.at).z, ground.value_or(-999));
        }
    EQUAL("", wrong);
    for (auto& course : Course::Load({ COURSES }))
        for (int i = 0; i < int(course.points.size()); i++)
        {
            auto to = course.points[size_t(i)];
            to.at = Metres(to.at);
            if (auto leg = Leg::Find(*world, Metres(course.StartFor(i)), to, Usual); !leg.problem.empty()) wrong += std::format(" {} {}: {}", course.name, i + 1, leg.problem);
        }
    EQUAL("", wrong);
}
