// The tests of what all course builders share. Each mod's own tests include them.
#include "Page.h"

using namespace CourseBuilder;

static Course Sample(const std::string& name = "Some walk")
{
    Course c;
    c.name = name, c.description = "Past the \"old\" mill", c.start = { 1.25f, -2, 3 };
    SetWorld(c, "here");
    c.points = { { { 100.1f, 0, 4 } }, { { 200, 5, 6 }, false, 8 } };
    return c;
}

/// map: null if the game's files cannot be read.
static Game TestGame(std::shared_ptr<const WalkMap> map)
{
    Game game;
    game.title = "A test", game.worlds = { { "here", "Here" } }, game.levels = game.indexed = true;
    game.load = [map](const std::string&, const std::atomic<bool>&) { return map ? std::make_shared<FlatWorld>(map) : nullptr; };
    return game;
}

TEST("Writes courses that it can read, and keeps what others wrote in them")
{
    auto text = Sample().Write(R"({"Props":[{"Name":"flag"}],"Name":"Old","WayPointConfig":{"Radius":3}})");
    auto j = Json::parse(text);
    CHECK(j["Props"][0]["Name"] == "flag" && j["WayPointConfig"]["Radius"] == 3 && j["WayPointList"][1]["Routed"] == "False");
    CHECK(text.find("100.1,") != std::string::npos);
    auto read = Course::Parse(text);
    CHECK(read && read->name == "Some walk" && read->description == Sample().description && WorldOf(*read, TestGame(nullptr)) == "here" && read->start.x == 1.25f);
    CHECK(read->points.size() == 2 && read->points[0].routed && read->points[0].range == 20 && !read->points[1].routed && read->points[1].range == 8);
    CHECK(Course::Parse(Sample().Write("rubbish")) && Course::Parse(Sample().Write("[1]")));
}

// --- planning --------------------------------------------------------------------------

TEST("A click goes to the nearest road that can be walked to")
{
    FlatWorld world(TwoRoads());
    auto a = Snap(world, 203, 30, false, std::nullopt);
    CHECK(a && std::abs(a->at.x - 203) < 6 && std::abs(a->at.y) < 0.5 && a->connected);
    CHECK(!Snap(world, 200, 250, false, std::nullopt));
    auto other = Snap(world, 200, 510, false, a->at);
    CHECK(other && std::abs(other->at.y - 500) < 0.5 && !other->connected);
    auto exact = Snap(world, 803, 2, true, a->at);
    CHECK(exact && exact->at.x == 803 && exact->at.y == 2 && std::abs(exact->at.z - 30) < 1);
}

TEST("Plans a course and measures it")
{
    FlatWorld world(TwoRoads());
    auto leg = Leg::Find(world, { 0, 0, 0 }, { { 1000, 0, 50 } }, Usual);
    CHECK(leg.problem.empty() && leg.warning.empty());
    BETWEEN(leg.metres, 999, 1001);
    CHECK(!Leg::Find(world, { 0, 0, 0 }, { { 500, 500, 0 } }, Usual).problem.empty());
    // The road passes by, but not near enough for it to count.
    CHECK(Leg::Find(world, { 0, 0, 0 }, { { 300, 60, 0 } }, Usual).problem.find("60 m") != std::string::npos);
    CHECK(Leg::Find(world, { 0, 0, 0 }, { { 300, 60, 0 }, true, 80 }, Usual).problem.empty());

    auto there = Profile::Of(leg.line);
    BETWEEN(there.climb, 48, 51);
    BETWEEN(there.descent, 0, 0.1);
    BETWEEN(there.steepest, 9.9, 10.1);
    CHECK(there.points.size() > 100 && there.points.size() <= Profile::MostPoints && there.points.back().at.z > 49.9);
    // And back to the start.
    auto line = leg.line;
    auto home = Leg::Find(world, { 1000, 0, 50 }, { { 0, 0, 0 } }, Usual);
    line.insert(line.end(), home.line.begin(), home.line.end());
    auto loop = Profile::Of(line);
    BETWEEN(loop.metres, 1998, 2002);
    BETWEEN(loop.climb - loop.descent, -0.5, 0.5);
    CHECK(Profile::Of({ { 1, 1, 1 } }).points.empty() && Profile::Of({ { 1, 1, 1 }, { 1, 1, 1 } }).points.empty());
}

TEST("Tells streets above each other apart")
{
    auto map = TwoRoads();
    // The road is at 0 m here. Nothing is above it.
    EQUAL(size_t(1), Levels(*map, { 200, 3, 0 }, std::nullopt).size());
    CHECK(Levels(*map, { 200, 250, 0 }, std::nullopt).empty());
}

// --- the user's files ------------------------------------------------------------------

TEST("Saves, changes and deletes only the user's own courses")
{
    TempFolder folder;
    auto mine = folder / "mine", theirs = folder / "theirs";
    Files::Write(theirs / "x.json", Sample("Taken").Write());
    Files::Write(folder / "secret.json", Sample("Secret").Write());
    Library library(mine, { theirs });
    library.remove = [](const std::filesystem::path& file) { return std::filesystem::remove(file); };
    CHECK(library.List().empty());

    std::string id;
    EQUAL("", library.Save(id, Sample("..\\..\\Caf\xC3\xA9: a <walk>?")));
    EQUAL("Caf_a_walk.json", id);
    EQUAL(size_t(1), library.List().size());
    // Under another name it is still the same file.
    Files::Write(mine / id, Sample("A").Write(R"({"Props":[1]})"));
    EQUAL("", library.Save(id, Sample("Another")));
    EQUAL("Caf_a_walk.json", id);
    CHECK(Files::Read(mine / id)->find("Props") != std::string::npos && library.List().at(0).course.name == "Another");
    std::string second;
    CHECK(!library.Save(second, Sample("aNOTHER")).empty() && !library.Save(second, Sample("Taken")).empty() && second.empty());
    // Different names may lead to the same file name.
    EQUAL("", library.Save(second, Sample("Caf a walk")));
    EQUAL("Caf_a_walk_2.json", second);
    for (auto name : { "courses", "con", "\xE6\xA3\xAE" })
    {
        std::string other;
        EQUAL("", library.Save(other, Sample(name)));
        CHECK(other.starts_with("course_"));
    }

    for (std::string elsewhere : { "..\\secret.json", "../secret.json", "nothing.json", "" }) CHECK(!library.Delete(elsewhere).empty());
    std::string outside = "..\\secret.json";
    CHECK(!library.Save(outside, Sample("New")).empty());
    CHECK(Course::Parse(*Files::Read(folder / "secret.json"))->name == "Secret");
    EQUAL("", library.Delete(second));
    CHECK(!std::filesystem::exists(mine / second));

    auto bad = [](auto&& change) { auto c = Sample(); change(c); return !Library::Check(c).empty(); };
    CHECK(bad([](Course& c) { c.name = ""; }) && bad([](Course& c) { c.name = "a\nb"; }) && bad([](Course& c) { c.points.clear(); }));
    CHECK(bad([](Course& c) { c.points[0].range = 1; }) && bad([](Course& c) { c.start.x = NAN; }) && Library::Check(Sample()).empty());
}

TEST("Courses that came with the mod can only be copied")
{
    TempFolder folder;
    Files::Write(folder / "a.json", Sample("Theirs").Write());
    Files::Write(folder / "b.json", Sample("Mine").Write());
    Files::Write(folder / "courses.json", R"({"CourseList":[{"Name":"Theirs","Description":"1 mile."},5,{"Name":7}]})");
    Library library(folder.path, {}, true);
    library.remove = [](const std::filesystem::path& file) { return std::filesystem::remove(file); };
    CHECK(library.List().size() == 1 && library.List()[0].course.name == "Mine");
    CHECK(library.Theirs().size() == 1 && library.Theirs()[0].description == "1 mile.");
    std::string id = "a.json", copy;
    CHECK(!library.Save(id, Sample("Other")).empty() && !library.Delete("a.json").empty() && !library.Save(copy, Sample("theirs")).empty());
    EQUAL("", library.Save(copy, Sample("My Theirs")));
    // Unless the index says nothing about that.
    CHECK(Library(folder.path).List().size() == 3 && Library(folder.path).Theirs().empty());
    Files::Write(folder / "courses.json", "[");
    CHECK(library.List().size() == 3 && library.Theirs().empty());
}

// --- what the page asks ----------------------------------------------------------------

TEST("Answers only its own page")
{
    Page page(TestGame(nullptr));
    EQUAL("<secret> A test", page.api.Handle({ "GET", "/", "127.0.0.1:5", "", "" }).body);
    EQUAL(403, page.api.Handle({ "GET", "/", "evil.example:5", "", "" }).status);
    EQUAL(403, page.api.Handle({ "GET", "/api/courses", "127.0.0.1:5", "", "" }).status);
    EQUAL(403, page.api.Handle({ "GET", "/api/courses", "evil.example", "secret", "" }).status);
    EQUAL(404, page.api.Handle({ "GET", "/../Main.cpp", "127.0.0.1:5", "", "" }).status);
    EQUAL(404, page.Ask("world/mars").status);
    EQUAL(404, page.Ask("save").status); // not by only opening an address
    EQUAL(400, page.Ask("save", { { "course", 5 } }).status);
    EQUAL(400, page.api.Handle({ "POST", "/api/plan", "127.0.0.1:5", "secret", "{" }).status);
    CHECK(page.Wait("world/here")["state"] == "failed" && page.Wait("tours/here")["state"] == "failed");
    EQUAL(409, page.Ask("picture/plain/here").status);
}

TEST("Plans, saves and opens a course for the page")
{
    Page page(TestGame(TwoRoads()));
    auto world = page.Wait("world/here");
    CHECK(world["state"] == "ready" && world["reach"] == 2000 && world["places"][0]["name"] == "Here" && world["looks"][0]["id"] == "plain");
    EQUAL("whole", page.Ask("picture/plain/here").body);
    EQUAL("3 1", page.Ask("tile/plain/here/3/1").body);
    for (auto none : { "tile/plain/here/4/0", "tile/plain/here/0", "tile/", "tile/plain/here/-1/1", "tile/plain/here/x/1", "tile/plain/here/nan/1", "tile/plain/mars/1/1", "tile/other/here/1/1", "picture/other/here", "picture/" }) EQUAL(404, page.Ask(none).status);

    auto snap = [&](Json what) { what["world"] = "here"; return page.Good("snap", what); };
    auto a = snap({ { "x", 0 }, { "y", 9 } }), b = snap({ { "x", 400 }, { "y", 9 }, { "from", a["at"] }, { "height", 30 } });
    CHECK(b["connected"] == true && snap({ { "x", 0 }, { "y", 250 } })["at"].is_null());
    EQUAL(400, page.Ask("snap", { { "world", "here" }, { "x", 1e9 }, { "y", 0 } }).status);
    EQUAL(size_t(1), page.Good("levels", { { "world", "here" }, { "at", a["at"] }, { "from", nullptr } })["levels"].size());
    Json course = { { "name", "Along" }, { "world", "here" }, { "start", a["at"] }, { "points", { { { "at", b["at"] }, { "routed", true }, { "range", 20 } } } } };

    // Walking is as on the belt. Running is faster in the game, so it is less far on the belt.
    CHECK(std::abs(GameMps(3, ModSettings()) * MphPerMps - 3) < 0.1 && GameMps(9, ModSettings()) * MphPerMps > 10);
    for (double mph : { 3.0, 6.0, 9.0 })
    {
        double more = GameMps(mph, ModSettings()) * MphPerMps / mph;
        course["mph"] = mph;
        auto plan = page.Good("plan", course);
        double metres = plan["metres"], belt = plan["beltMetres"], seconds = plan["seconds"];
        CHECK(plan["legs"][0]["problem"] == "");
        BETWEEN(metres, 390, 410);
        BETWEEN(metres / belt, more - 0.01, more + 0.01);
        BETWEEN(belt / seconds * MphPerMps, mph - 0.01, mph + 0.01);
    }
    auto wrong = course;
    wrong["points"][0] = { { "at", { 0, 500, 0 } }, { "routed", false } };
    CHECK(page.Good("plan", wrong)["legs"][0]["warning"] == "goes too far north");
    wrong["world"] = "mars";
    EQUAL(404, page.Ask("save", { { "id", "" }, { "course", wrong } }).status);

    auto id = page.Good("save", { { "id", "" }, { "course", course } })["id"];
    auto courses = page.Good("courses")["courses"];
    CHECK(courses.size() == 1 && courses[0]["id"] == id && courses[0]["course"]["points"] == course["points"] && courses[0]["course"]["start"] == course["start"]);
    EQUAL(422, page.Ask("save", { { "id", "" }, { "course", course } }).status);
    EQUAL(422, page.Ask("delete", { { "id", "..\\x.json" } }).status);
    // One that is in the mod's list is not the user's any more.
    Files::Write(page.folder / "courses.json", R"({"CourseList":[{"Name":"Along"}]})");
    CHECK(page.Good("courses")["courses"].empty() && page.Wait("tours/here")["courses"][0]["name"] == "Along");
}
