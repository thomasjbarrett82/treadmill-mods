#include <Windows.h>
#include <cstdlib>
#include <fstream>

#include "Core/Course.h"
#include "Core/Guide.h"
#include "Core/Places.h"
#include "TempFolder.h"
#include "Test.h"

using namespace CyberRun;

static const std::atomic<bool> Never = false;

// --- a small archive of our own ----------------------------------------------------------

/// Puts numbers one after another.
struct Out
{
    std::string data;
    template <class T>
    Out& Put(T value) { data.append(reinterpret_cast<const char*>(&value), sizeof value); return *this; }
    Out& Add(const Out& other) { data += other.data; return *this; }
};

/// A property with its name, a type that nobody reads, and its size.
static Out Property(std::uint16_t name, const Out& value) { return Out().Put(name).Put<std::uint16_t>(1).Put(std::uint32_t(value.data.size() + 4)).Add(value); }

static Out ResourceFile(const Out& root, const std::vector<std::string>& names)
{
    Out texts, list;
    for (auto& n : names) list.Put(std::uint32_t(texts.data.size())).Put(0u), texts.data += n + '\0';
    std::uint32_t at = 40 + 120, namesAt = at + std::uint32_t(texts.data.size()), objectsAt = namesAt + std::uint32_t(list.data.size()), rootAt = objectsAt + 24;
    Out file;
    file.data = "CR2W" + std::string(36, '\0');
    std::pair<std::uint32_t, std::uint32_t> tables[10]{ { at, std::uint32_t(texts.data.size()) }, { namesAt, std::uint32_t(names.size()) } };
    tables[4] = { objectsAt, 1 };
    for (auto [place, count] : tables) file.Put(place).Put(count).Put(0u);
    file.Add(texts).Add(list).Put(0ull).Put(std::uint32_t(root.data.size())).Put(rootAt).Put(0ull).Add(root);
    return file;
}

/// Two pavements that meet, a crossing, and a road beside them.
static void WriteArchive(const std::filesystem::path& game, size_t cut = 0)
{
    std::vector<std::string> names{ "", "data", "lanes", "flags" };
    Out lanes;
    std::uint16_t flags[] = { 11, 299, 11, 17 };
    lanes.Put(4u);
    for (auto f : flags) lanes.Put<std::uint8_t>(0).Add(Property(3, Out().Put(f))).Put<std::uint16_t>(0);
    Out data;
    data.Put<std::uint8_t>(0).Add(Property(2, lanes)).Put<std::uint16_t>(0);
    Out kinds;
    kinds.Put<std::uint8_t>(0).Add(Property(1, data)).Put<std::uint16_t>(0);

    std::vector<std::vector<Vec3>> lines{ { { 0, 0, 0 }, { 100, 0, 0 } }, { { 100, 0, 0 }, { 100, 12, 0 } }, { { 100, 13, 0 }, { 400, 13, 0 } }, { { 0, 5, 0 }, { 400, 5, 0 } } };
    Out polygons, links;
    polygons.Put<std::uint8_t>(0).Put<std::uint16_t>(0).Put(4u);
    links = polygons;
    for (std::uint16_t i = 0; i < 4; i++)
    {
        polygons.Put(i).Put<std::uint8_t>(2);
        for (auto& p : lines[i]) polygons.Put(p.x).Put(p.y).Put(p.z);
        polygons.Put<std::uint8_t>(1).Put(0.f).Put(0.f);
        bool leads = i == 1;
        links.Put(i).Put(std::uint8_t(leads));
        if (leads) links.Put<std::uint16_t>(2).Put<std::uint16_t>(0).Put(12.f).Put(0.f);
        links.Put<std::uint8_t>(0);
    }

    std::vector<std::pair<const char*, Out>> files{ { "traffic_persistent", ResourceFile(kinds, names) }, { "lane_polygons", ResourceFile(polygons, names) }, { "lane_connections", ResourceFile(links, names) } };
    Out body, list, segments;
    std::uint32_t number = 0;
    for (auto& [name, file] : files)
    {
        list.Put(Archives::Hash(std::string("base\\worlds\\03_night_city\\sectors\\_generated\\traffic\\all.") + name)).Put(0ll).Put(0u).Put(number).Put(number + 1).Put(0ull);
        list.data += std::string(20, '\0');
        segments.Put(std::uint64_t(40 + body.data.size())).Put(std::uint32_t(file.data.size())).Put(std::uint32_t(file.data.size()));
        body.Add(file);
        number++;
    }
    Out archive;
    archive.data = "RDAR";
    archive.Put(12u).Put(std::uint64_t(40 + body.data.size())).Put(std::uint32_t(28 + list.data.size() + segments.data.size()));
    archive.data.resize(40);
    archive.Add(body).Put(8u).Put(0u).Put(0ull).Put(3u).Put(3u).Put(0u).Add(list).Add(segments);
    if (cut) archive.data.resize(archive.data.size() * cut / 100);
    auto folder = game / "archive" / "pc" / "content";
    std::filesystem::create_directories(folder);
    std::ofstream(folder / "test.archive", std::ios::binary) << archive.data;
}

TEST("Reads the lanes from an archive and joins them")
{
    TempFolder game;
    WriteArchive(game.path);
    auto map = WalkMap::Load(Archives(game.path), Never);
    CHECK(map);
    int from = map->Nearest({ 0, 1, 0 }, 5), to = map->Nearest({ 400, 14, 0 }, 5, from);
    CHECK(from != WalkMap::None && to != WalkMap::None);
    EQUAL(int(WalkMap::Kind::Pavement), int(map->KindAt(from)));
    // The road is as short, but the pavement is better.
    auto way = map->Find(from, to, true, Never);
    CHECK(!way.empty());
    for (int p : way) CHECK(map->KindAt(p) < WalkMap::Kind::Road);
    CHECK(map->Find(from, to, true, std::atomic<bool>(true)).empty());
    // Along the street in the direction we face, and not back.
    auto ahead = map->Ahead(map->Nearest({ 200, 13, 0 }, 3), 90, 100, {});
    CHECK(map->At(ahead.back()).x > 290);
    CHECK(map->Nearest({ 200, 300, 0 }, 50) == WalkMap::None);
}

TEST("Survives damaged and missing archives")
{
    for (size_t part = 1; part < 100; part += 7)
    {
        TempFolder game;
        WriteArchive(game.path, part);
        CHECK(!WalkMap::Load(Archives(game.path), Never));
    }
    CHECK(!WalkMap::Load(Archives("Z:/missing"), Never));
    // Any single wrong byte: whatever comes out, it must not crash.
    TempFolder game;
    WriteArchive(game.path);
    auto file = game / "archive" / "pc" / "content" / "test.archive";
    auto good = *Files::Read(file);
    for (size_t i = 40; i < good.size(); i += 5)
    {
        auto bad = good;
        bad[i] = static_cast<char>(-1);
        std::ofstream(file, std::ios::binary) << bad;
        WalkMap::Load(Archives(game.path), Never);
    }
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

// --- the real thing ------------------------------------------------------------------

std::filesystem::path RealGame()
{
    char* text = nullptr;
    size_t length;
    _dupenv_s(&text, &length, "CYBERPUNK_DIR");
    std::filesystem::path folder = text ? text : "C:/Program Files (x86)/Steam/steamapps/common/Cyberpunk 2077";
    free(text);
    return folder;
}

static std::shared_ptr<const WalkMap> NightCity()
{
    static auto map = WalkMap::Load(Archives(RealGame()), Never);
    return map;
}
#define NEEDS_GAME if (!std::filesystem::exists(RealGame() / "bin/x64/Cyberpunk2077.exe")) SKIP("set CYBERPUNK_DIR to the game's folder")

// The game replaces Oodle's allocator by one that stops the game when it is used.
static int oodleAllocations = 0;
static void* OodleAllocate(std::int64_t size, std::int32_t align) { oodleAllocations++; return _aligned_malloc(size_t(size), size_t(align)); }
static void OodleFree(void* memory) { _aligned_free(memory); }

TEST("Unpacks the game's files without Oodle's allocator, which stops the game")
{
    NEEDS_GAME;
    auto library = LoadLibraryW((RealGame() / "bin/x64/oo2ext_7_win64.dll").c_str());
    CHECK(library != nullptr);
    using SetAllocators = void(void* (*)(std::int64_t, std::int32_t), void (*)(void*));
    auto set = reinterpret_cast<SetAllocators*>(GetProcAddress(library, "OodleCore_Plugins_SetAllocators"));
    CHECK(set != nullptr);
    if (!set) return;
    set(OodleAllocate, OodleFree);
    oodleAllocations = 0;
    CHECK(WalkMap::Load(Archives(RealGame()), Never) != nullptr);
    CHECK(oodleAllocations == 0);
}

TEST("Rather walks on a pavement than on the edge of a road, and there rather than on the road")
{
    using enum WalkMap::Kind;
    EQUAL(int(Pavement), int(WalkMap::KindOf(11)));
    EQUAL(int(Pavement), int(WalkMap::KindOf(40970)));
    EQUAL(int(Verge), int(WalkMap::KindOf(139)));
    EQUAL(int(Path), int(WalkMap::KindOf(41098))); // closed to the crowds, but away from the roads
    // From one end to the other: straight on along the first lane, or 20 m aside along the second, which is 40 % longer.
    auto way = [](std::uint16_t straight, std::uint16_t round) {
        std::vector<WalkMap::Lane> lanes(2);
        lanes[0] = { straight, { { 0, 0, 0 }, { 0, 100, 0 } }, {} };
        lanes[1] = { round, { { 0, 0, 0 }, { 20, 0, 0 }, { 20, 100, 0 }, { 0, 100, 0 } }, {} };
        auto map = WalkMap::Build(lanes);
        auto points = map->Find(map->Nearest({ 0, 0, 0 }, 1, map->Nearest({ 0, 100, 0 }, 1, 0)), map->Nearest({ 0, 100, 0 }, 1, 0), true, Never);
        double aside = 0;
        for (int p : points) aside = std::max(aside, double(map->At(p).x));
        return aside;
    };
    BETWEEN(way(139, 11), 19, 21);
    BETWEEN(way(11, 11), 0, 1);
    BETWEEN(way(139, 17), 0, 1);
    BETWEEN(way(17, 139), 19, 21);
}

TEST("Every course can be walked, nearly all on pavements, and is as long as it says")
{
    NEEDS_GAME;
    auto map = NightCity();
    CHECK(map && map->Count() > 200000);
    std::string wrong;
    for (auto& course : Course::Load({ COURSES }))
    {
        Vec3 at = course.start;
        double all = 0, foot = 0;
        for (auto& p : course.points)
        {
            int from = map->Nearest(at, 2), to = map->Nearest(p.at, 2, from);
            CHECK(from != WalkMap::None && to != WalkMap::None);
            auto way = map->Find(from, to, true, Never);
            CHECK(!way.empty());
            for (size_t i = 1; i < way.size(); i++)
            {
                double length = (map->At(way[i]) - map->At(way[i - 1])).Length();
                all += length;
                if (std::max(map->KindAt(way[i]), map->KindAt(way[i - 1])) < WalkMap::Kind::Road) foot += length;
            }
            at = p.at;
        }
        double miles = all / 1609.344, says = *Text::Number(course.description.substr(0, course.description.find(' ')));
        if (std::abs(miles - says) > 0.1 || (foot / all < 0.88 && course.name != "Badlands Highway")) wrong += std::format("{} {:.2f} mi, {:.0f}% on foot; ", course.name, miles, 100 * foot / all);
    }
    EQUAL("", wrong);
}

TEST("Every place is on a street")
{
    NEEDS_GAME;
    for (auto& place : Place::All())
    {
        int p = NightCity()->Nearest(place.at, 1);
        if (p == WalkMap::None || (NightCity()->At(p) - place.at).Length() > 1) FAIL(place.name);
    }
}

TEST("The guide follows the street without a destination")
{
    NEEDS_GAME;
    Guide guide;
    guide.Prepare([](const std::atomic<bool>&) { return NightCity(); });
    Vec3 at = Place::All()[0].at;
    double heading = 0, walked = 0;
    for (int frame = 0; walked < 3000; frame++)
    {
        auto aim = guide.Next(at, heading, std::nullopt, true, WalkOn::Pavements, 5);
        if (!aim) { if (frame > 30000) FAIL(guide.Problem()); std::this_thread::sleep_for(std::chrono::milliseconds(5)); continue; }
        Vec3 d = *aim - at;
        heading = Angle::Of(d.x, d.y);
        at = at + d * float(5 / 30.0 / std::max(d.Flat(), 1.0));
        walked += 5 / 30.0;
        if (frame % 200 == 0) std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }
    CHECK((at - Place::All()[0].at).Flat() > 100);
}
