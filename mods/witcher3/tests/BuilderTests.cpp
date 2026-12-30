#include <fstream>

#include "Api.h"
#include "Core/Tours.h"
#include "Core/DrawnMap.h"
#include "GameText.h"
#include "Page.h"
#include "Pins.h"
#include "TempFolder.h"
#include "Test.h"

using namespace WitcherRun;
using namespace CourseBuilder;

static const std::atomic<bool> Never = false;

// In MapTests.cpp
void WriteLand(const std::filesystem::path& game, size_t cut, float netNorth, float netHeight);
std::filesystem::path RealGame();
std::shared_ptr<const WalkMap> RealMap(const std::string& world);
#define NEEDS_GAME if (!std::filesystem::exists(RealGame() / "bin/x64_dx12/witcher3.exe")) SKIP("set WITCHER3_DIR to the game's folder")

template <class T> static std::string Raw(T value) { return std::string(reinterpret_cast<const char*>(&value), sizeof value); }

// --- the game's files ------------------------------------------------------------------

static std::uint8_t Secret(std::uint32_t secret, size_t length, size_t i)
{
    std::uint32_t k = secret >> 8 & 0xFFFF;
    for (; i > 0; i--) k = (k << 1 | k >> 15) & 0xFFFF;
    return std::uint8_t((length + 1) * k);
}

static std::string TextFile(std::uint32_t secret, const std::vector<std::tuple<std::string, std::uint32_t, std::string>>& texts)
{
    std::string file = "RTSW" + Raw(164u) + Raw<std::uint16_t>(0), body, list, keys;
    for (auto& [key, id, text] : texts)
    {
        list += Raw(id ^ secret) + Raw(std::uint32_t(body.size())) + Raw(std::uint32_t(text.size()));
        keys += Raw(GameText::Hash(key)) + Raw(id ^ secret);
        for (size_t i = 0; i < text.size(); i++) body += char(text[i] ^ Secret(secret, text.size(), i));
        body += '\0';
    }
    char count = char(texts.size());
    return file + count + list + count + keys + char(body.size() & 0x3F | 0x40) + char(body.size() >> 6) + body;
}

TEST("Reads the game's texts in any language")
{
    for (std::uint32_t secret : { 0x79321793u, 0u })
    {
        auto file = TextFile(secret, { { "map_location_crossroads", 1071192, "Crossroads" }, { "map_location_mill", 1071187, "M\xC3\xBChle" } });
        GameText texts(file);
        EQUAL("Crossroads", texts.Find("map_location_Crossroads").value_or(""));
        EQUAL("M\xC3\xBChle", texts.Find("map_location_mill").value_or(""));
        CHECK(!texts.Find("map_location_nowhere"));
        for (size_t i = 0; i < file.size(); i++)
        {
            GameText(file.substr(0, i)).Find("map_location_mill");
            auto bad = file;
            bad[i] = static_cast<char>(-1);
            GameText(bad).Find("map_location_mill");
        }
    }
    CHECK(!GameText::Load("Z:/missing", "en").Find("map_location_mill"));
}

/// A file with a signpost, a monster nest, and a harbour without a place to arrive.
static Bytes PinFile()
{
    std::vector<std::string> names{ "" };
    auto word = [&](const std::string& w) {
        auto at = std::ranges::find(names, w);
        if (at == names.end()) names.push_back(w), at = names.end() - 1;
        return Raw(std::uint16_t(at - names.begin()));
    };
    auto field = [&](const char* name, const char* type, const std::string& value) { return word(name) + word(type) + Raw(std::uint32_t(value.size() + 4)) + value; };
    auto object = [&](const std::string& fields) { return std::string(1, '\0') + fields + Raw<std::uint16_t>(0); };
    auto at = [&](float x, float y, float z) { return object(field("X", "Float", Raw(x)) + field("Y", "Float", Raw(y)) + field("Z", "Float", Raw(z))); };
    auto pin = [&](const char* tag, const char* type, const std::string& rest) {
        return object(field("entityName", "CName", word(tag)) + field("somethingNew", "Uint32", Raw(7u)) + field("entityPosition", "Vector", at(1, 2, 3)) + field("entityType", "CName", word(type)) + rest);
    };
    auto pins = pin("mill", "RoadSign", field("fastTravelTeleportWayPointPosition", "Vector", at(10, 20, 30)) + field("fastTravelTeleportWayPointRotation", "EulerAngles", object(field("Yaw", "Float", Raw(90.f)))))
        + pin("beast", "MonsterNest", "") + pin("old_harbour", "Harbor", field("fastTravelTeleportWayPointPosition", "Vector", at(0, 0, 0)));
    auto body = object(field("mappinsInfo", "array:2,0,SEntityMapPinInfo", Raw(3u) + pins));
    std::string words, table;
    for (auto& n : names) table += Raw(std::uint32_t(words.size())) + Raw(0u), words += n + '\0';
    std::uint32_t strings = 0xA0, list = strings + std::uint32_t(words.size()), entry = list + std::uint32_t(table.size()), begin = entry + 24;
    std::string head = "CR2W" + std::string(0x9C, '\0');
    auto put = [&](size_t where, std::uint32_t value) { head.replace(where, 4, Raw(value)); };
    put(0x28, strings), put(0x34, list), put(0x38, std::uint32_t(names.size())), put(0x58, entry), put(0x5C, 1);
    auto file = head + words + table + Raw(0u) + Raw(0u) + Raw(std::uint32_t(body.size())) + Raw(begin) + Raw(0ull) + body;
    return Bytes(file.begin(), file.end());
}

TEST("Reads the signposts from the game's files, also from damaged ones")
{
    auto file = PinFile();
    auto pins = Pin::Read(file);
    EQUAL(size_t(3), pins.size());
    CHECK(pins[0].tag == "mill" && pins[0].type == "RoadSign" && pins[0].at.x == 10 && pins[0].at.z == 30 && pins[0].heading == -90);
    CHECK(pins[2].tag == "old_harbour" && pins[2].at.y == 2 && pins[2].heading == 0);
    for (size_t i = 0; i < file.size(); i++)
    {
        Pin::Read(Bytes(file.begin(), file.begin() + std::ptrdiff_t(i)));
        for (int wrong : { 0xFF, 0x00, 0x7F })
        {
            auto bad = file;
            bad[i] = std::uint8_t(wrong);
            Pin::Read(bad);
        }
    }
}

TEST("Unpacks the game's pictures")
{
    // One block: red, blue and the two between, in the first four points, and then red.
    Bytes block{ 0x00, 0xF8, 0x1F, 0x00, 0b11100100, 0, 0, 0 };
    auto image = DrawnMap::Unpack(block, 4, 4, false);
    CHECK(image && image->rgb.size() == 48);
    EQUAL(std::string("\xFF\0\0\0\0\xFF\xAA\0\x55\x55\0\xAA\xFF\0\0", 15), image->rgb.substr(0, 15));
    block.insert(block.begin(), 8, 0xAB);
    CHECK(DrawnMap::Unpack(block, 4, 4, true)->rgb == image->rgb);
    CHECK(!DrawnMap::Unpack(block, 8, 4, true) && !DrawnMap::Unpack(block, 0, 0, true) && !DrawnMap::Unpack(block, 5, 4, true));
}

TEST("Survives a damaged file of pictures")
{
    TempFolder game;
    auto file = game.path / "content" / "content0" / "texture.cache";
    std::string name = "gameplay\\gui_new\\minimaps\\prolog_village\\tile8x9.jpg";
    // A picture that says it is packed but is not, its name, its entry and the end.
    std::string page(4096, '\1'), entry = Raw(0u) + Raw(0u) + Raw(0u) + Raw(100u) + Raw(16u) + Raw(16u) + Raw<std::uint16_t>(4) + Raw<std::uint16_t>(4) + std::string(20, '\0') + Raw<std::uint16_t>(0x408) + Raw<std::uint16_t>(0);
    std::string good = page + name + '\0' + entry + Raw(0ull) + Raw(1u) + Raw(1u) + Raw(std::uint32_t(name.size() + 1)) + Raw(0u) + "HCXT" + Raw(7u);
    Files::Write(file, good);
    auto& land = *Land::Find("prolog_village");
    {
        DrawnMap map(game.path, land);
        CHECK(map.Tiles() == std::vector{ std::pair(8, 9) } && !map.Tile(8, 9) && !map.Tile(1, 1));
    }
    for (size_t i = 4096; i < good.size(); i++)
    {
        auto bad = good;
        bad[i] = static_cast<char>(-1);
        Files::Write(file, i % 2 ? bad : good.substr(0, i));
        DrawnMap(game.path, land).Tile(8, 9);
    }
}

// --- for the shared tests, and what the page asks ---------------------------------------

std::shared_ptr<const WalkMap> CourseBuilder::TwoRoads()
{
    std::vector<Vec3> points;
    std::vector<WalkMap::Kind> kinds;
    std::vector<WalkMap::Edge> edges;
    for (int road = 0; road < 2; road++)
        for (int i = 0; i <= 100; i++)
        {
            points.push_back({ float(i * 10), road * 500.f, std::max(0, i - 50) * 1.f }), kinds.push_back(WalkMap::Kind::Road);
            if (i) edges.push_back({ int(points.size()) - 2, int(points.size()) - 1, WalkMap::Kind::Road });
        }
    return WalkMap::Build(points, kinds, edges);
}

TEST("Shows a land to the page")
{
    TempFolder game, documents;
    WriteLand(game.path, 0, 100, 24);
    Page page(OpenGame(game.path, documents.path));
    EQUAL(size_t(5), page.Good("start")["worlds"].size());
    auto land = page.Wait("world/prolog_village");
    CHECK(land["state"] == "ready" && land["reach"] == 1000 && land["looks"].size() == 1); // there is no drawing
    CHECK(page.Ask("picture/ground/prolog_village").body.starts_with("\x89PNG"));
    CHECK(page.Ask("tile/ground/prolog_village/8/8").body.starts_with("\x89PNG"));
    for (auto none : { "tile/ground/prolog_village/0/0", "tile/drawn/prolog_village/8/8", "picture/drawn/prolog_village", "tile/ground/mars/8/8" }) EQUAL(404, page.Ask(none).status);

    auto a = page.Good("snap", { { "world", "prolog_village" }, { "x", 20 }, { "y", 90 } }), b = page.Good("snap", { { "world", "prolog_village" }, { "x", 100 }, { "y", 90 }, { "from", a["at"] } });
    CHECK(b["connected"] == true);
    Json course = { { "name", "Around" }, { "world", "prolog_village" }, { "start", a["at"] }, { "points", { { { "at", b["at"] }, { "routed", true }, { "range", 20 } } } } };
    auto plan = page.Good("plan", course);
    CHECK(plan["legs"][0]["problem"] == "" && plan["metres"] > 160); // around the wall
    // Straight there is a wall.
    course["points"][0]["routed"] = false;
    plan = page.Good("plan", course);
    CHECK(plan["legs"][0]["warning"] != "" && plan["metres"] < 100);
    page.Good("save", { { "id", "" }, { "course", course } });
    EQUAL("prolog_village", page.Good("courses")["courses"][0]["course"]["world"].get<std::string>());
}

// --- the real thing --------------------------------------------------------------------

TEST("Knows the signposts of every land by name, and nearly all are on its map")
{
    NEEDS_GAME;
    auto texts = GameText::Load(RealGame(), "en");
    EQUAL("Crossroads", texts.Find("map_location_crossroads").value_or(""));
    for (auto [world, count] : { std::pair("prolog_village", 10), { "novigrad", 123 }, { "skellige", 73 }, { "kaer_morhen", 5 }, { "bob", 50 } })
    {
        auto places = Pin::Places(RealGame(), world, texts);
        EQUAL(count, int(places.size()));
        auto map = RealMap(world);
        int on = 0;
        for (auto& p : places) on += map->Nearest(p.at, 40) != WalkMap::None;
        BETWEEN(on, count * 0.9, count);
        CHECK(std::ranges::none_of(places, [](auto& p) { return p.name.contains('_'); }));
    }
    for (auto language : { "ar", "de", "jp", "pl", "ru", "zh" }) CHECK(GameText::Load(RealGame(), language).Find("map_location_windmill"));
}

TEST("The game's drawing of every land is there, and its water is where the ground is low")
{
    NEEDS_GAME;
    for (auto world : { "prolog_village", "novigrad", "skellige", "kaer_morhen", "bob" })
    {
        auto& land = *Land::Find(world);
        DrawnMap map(RealGame(), land);
        CHECK(map.Tiles().size() >= 24);
        if (world == std::string("kaer_morhen") || world == std::string("bob")) continue; // little water at height 0
        LandTiles files(RealGame(), land);
        int same = 0, all = 0;
        auto tiles = map.Tiles();
        for (size_t n = 0; n < tiles.size(); n += tiles.size() / 20 + 1)
        {
            auto [x, y] = tiles[n];
            auto image = map.Tile(x, y);
            auto height = files.Height(x, y);
            CHECK(image);
            int side = int(std::sqrt(height.size() / 2.0) + 0.5);
            for (int j = 0; j < 32; j++)
                for (int i = 0; i < 32; i++)
                {
                    size_t p = (size_t(31 - j) * image->height / 32 * image->width + size_t(i) * image->width / 32) * 3, h = (size_t(j) * side / 32 * side + size_t(i) * side / 32) * 2;
                    bool blue = static_cast<unsigned char>(image->rgb[p + 2]) > static_cast<unsigned char>(image->rgb[p]);
                    bool low = land.low + (height[h] | height[h + 1] << 8) / 65535.0 * land.range < 0;
                    same += blue == low, all++;
                }
        }
        if (same < all * 0.85) FAIL(std::format("{}: only {}% fits", world, 100 * same / all));
    }
}

TEST("The guide walks a course to its end as it was planned")
{
    NEEDS_GAME;
    auto map = RealMap("prolog_village");
    auto places = Pin::Places(RealGame(), "prolog_village", GameText::Load(RealGame(), "en"));
    auto tours = Tours("prolog_village", places, *map, Never);
    CHECK(!tours.empty());
    // As the page does it: every point goes to a road, and the course is saved and read again.
    Course course = tours.front();
    course.name = "Mine";
    FlatWorld world(map);
    course.start = Snap(world, course.start.x, course.start.y, false, std::nullopt)->at;
    for (auto& p : course.points) p.at = Snap(world, p.at.x, p.at.y, false, course.start)->at;
    course = *Course::Parse(course.Write());
    double planned = 0, walked = 0;
    for (int i = 0; i < int(course.points.size()); i++)
    {
        auto leg = Leg::Find(world, course.StartFor(i), course.points[size_t(i)], WalkOn::Roads);
        EQUAL("", leg.problem);
        planned += leg.metres;
    }
    Guide guide;
    guide.Prepare([map](const std::atomic<bool>&) { return map; });
    CourseProgress progress(course, 0);
    Vec3 at = course.start;
    double heading = 0;
    for (int waits = 0; !progress.Finished() && walked < planned * 1.5;)
    {
        if (progress.Update(at)) continue;
        auto aim = guide.Next(at, heading, progress.Next()->at, true, WalkOn::Roads, 5);
        if (!aim) { if (++waits > 3000) FAIL(guide.Problem()); std::this_thread::sleep_for(std::chrono::milliseconds(5)); continue; }
        Vec3 d = *aim - at;
        heading = Angle::Of(d.x, d.y);
        at = at + d * float(0.2 / std::max(d.Flat(), 0.2));
        walked += 0.2;
    }
    CHECK(progress.Finished());
    BETWEEN(walked / planned, 0.85, 1.05);
}
