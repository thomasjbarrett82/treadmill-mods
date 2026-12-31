#include <fstream>

#include "Server.h"

#include <lua.hpp>
#include <nlohmann/json.hpp>

#include "Runner.h"
#include "TempFolder.h"

using Json = nlohmann::json;

// --- the mod's Lua, a game that is not there, and the real plugin code between them -------

struct FakeInput : Input
{
    std::set<std::uint32_t> pressed; // by the player
    bool focused = true;
    std::string copied;
    bool Focused() const override { return focused; }
    bool Down(std::uint32_t key) const override { return pressed.contains(key); }
    std::string Clipboard() const override { return copied; }
};

static Json Pull(lua_State* lua, int at)
{
    switch (lua_type(lua, at))
    {
        case LUA_TBOOLEAN: return bool(lua_toboolean(lua, at));
        case LUA_TNUMBER: { double n = lua_tonumber(lua, at); return n == std::floor(n) && std::abs(n) < 1e9 ? Json(int(n)) : Json(n); }
        case LUA_TSTRING: return lua_tostring(lua, at);
        case LUA_TTABLE:
        {
            Json all;
            for (lua_pushnil(lua); lua_next(lua, at < 0 ? at - 1 : at); lua_pop(lua, 1))
                if (lua_type(lua, -2) == LUA_TNUMBER) all.push_back(Pull(lua, -1));
                else all[lua_tostring(lua, -2)] = Pull(lua, -1);
            return all;
        }
        default: return nullptr;
    }
}

struct FakeGame
{
    static constexpr double Frame = 1 / 60.0;
    Winsock winsock;
    Server server;
    TempFolder folder;
    FakeInput input;
    std::unique_ptr<Runner> runner;
    lua_State* lua = luaL_newstate();
    double mph = 0;
    bool mayPrint = false;
    std::string received;

    explicit FakeGame(std::string settings = "", const std::filesystem::path& game = "Z:/missing", const char* course = nullptr)
    {
        Folder::Use(folder.path);
        std::filesystem::create_directories(folder / Folder::Courses);
        if (course) Files::Write(folder / Folder::Courses / "test.json", course);
        Files::Write(folder / Folder::Settings, std::format("[DEVICES]\nBridgeAutoStart=False\nBridgePort={}\n", server.port) + settings);
        runner = std::make_unique<Runner>(input, game);
        server.Accept();
        luaL_openlibs(lua);
        lua_pushlightuserdata(lua, this);
        lua_pushcclosure(lua, [](lua_State* l) {
            auto self = static_cast<FakeGame*>(lua_touserdata(l, lua_upvalueindex(1)));
            lua_pushstring(l, self->runner->Tick(lua_tostring(l, 1)).c_str());
            return 1;
        }, 1);
        lua_setglobal(lua, "WitcherRun_Tick");
        Do("package.path = [[" LUA_SCRIPTS "/?.lua;" TESTS "/?.lua]] require('fakegame') require('init')");
    }
    ~FakeGame()
    {
        runner.reset();
        lua_close(lua);
        Folder::Use({});
    }
    void Do(const std::string& code)
    {
        if (luaL_dostring(lua, code.c_str())) FAIL(std::string("Lua: ") + lua_tostring(lua, -1));
    }
    Json Get(const std::string& what)
    {
        Do("return " + what);
        auto value = Pull(lua, -1);
        lua_pop(lua, 1);
        return value;
    }
    double Number(const std::string& field) { return Get("fake." + field).get<double>(); }
    void Say() { server.Say(std::format(R"({{"speed_mps":{},"stale":false,"status":"connected","session_m":120,"session_s":60}})" "\n", mph / MphPerMps)); }

    /// The belt goes at this speed, and the mod knows it.
    void Belt(double now)
    {
        mph = now;
        for (int i = 0; i < 5; i++) { Say(); Pause(0.02); }
    }
    void Run(double seconds, const std::function<void()>& each = [] {})
    {
        Stopwatch sinceSaid;
        Say();
        for (double t = 0; t < seconds; t += Frame)
        {
            if (sinceSaid.Seconds() > 0.2) sinceSaid.Restart(), Say();
            Do(std::format("fake.step({}) fake.frame()", Frame));
            if (!mayPrint) EQUAL("", Get("fake.printed").get<std::string>());
            each();
        }
        Take();
    }
    void Press(std::uint32_t key)
    {
        input.pressed.insert(key);
        Run(Frame * 2);
        input.pressed.erase(key);
        Run(Frame * 2);
    }
    bool Shows(const std::string& text)
    {
        for (auto& line : Get("fake.drawn"))
            if (line.get<std::string>().find(text) != std::string::npos) return true;
        return false;
    }
    /// What the mod has sent to the bridge.
    void Take()
    {
        u_long waiting = 0;
        while (ioctlsocket(server.client, FIONREAD, &waiting) == 0 && waiting > 0)
        {
            char buffer[4096];
            int got = recv(server.client, buffer, sizeof buffer, 0);
            if (got <= 0) return;
            received.append(buffer, size_t(got));
        }
    }
    void Menu(std::initializer_list<const char*> path)
    {
        Press(Keys::F7);
        for (auto title : path)
        {
            bool found = false;
            for (int i = 0; i < 200 && !found; i++)
            {
                found = Selected() == title;
                if (!found) Press(Keys::Num2);
            }
            if (!found) FAIL(std::string("not in the menu: ") + title);
            Press(Keys::Num5);
        }
    }
    std::string Selected()
    {
        return Json::parse(runner->Tick(Get("require('json').encode((function() local s = require('game').look(0) s.overlay = false return s end)())").get<std::string>()))
            .value("/menu/lines"_json_pointer, Json::array()).at(Json::parse(runner->Tick(Get("require('json').encode(require('game').look(0))").get<std::string>())).at("menu").at("selected").get<size_t>()).at("title");
    }
};

TEST("The script writes and reads JSON")
{
    FakeGame game;
    game.Do("j = require('json') t = j.decode([[ {\"a\":[1,2.5,-3e2],\"b\":{},\"c\":\"x\\n\\u00e9\\\"\\\\\",\"d\":true,\"e\":null,\"f\":[{\"g\":[]}]} ]])");
    CHECK(game.Get("#t.a == 3 and t.a[2] == 2.5 and t.a[3] == -300 and t.c == 'x\\n\\u{e9}\"\\\\' and t.d == true and t.e == nil and #t.f[1].g == 0") == true);
    auto written = Json::parse(game.Get("j.encode({ name = 'a\\t\"\\\\\\1', list = { 1, 2.25, true }, at = { x = -1e-7 } })").get<std::string>());
    CHECK(written["name"] == "a\t\"\\\x01" && written["list"] == Json::parse("[1,2.25,true]") && written["at"]["x"].get<double>() < 0);
    for (auto bad : { "", "{", "[1,]", "[1 2]", "{\\\"a\\\"}", "nope", "1 2", "\\\"x" })
        if (game.Get(std::format("pcall(j.decode, \"{}\") == false", bad)) != true) FAIL(bad);
    CHECK(game.Get("pcall(j.encode, { 0/0 }) == false") == true);
}

TEST("Walks, runs and sprints at the belt's pace, and stops with it")
{
    for (double real : { 1.0, 0.85 }) // the game may be a little different from what we think
    {
        FakeGame game;
        game.Do(std::format("fake.real = {} fake.walkToggle = true", real));
        game.Run(0.5);
        CHECK(game.Shows("WitcherRun loaded"));
        game.Belt(3);
        game.Run(0.5);
        EQUAL(0.0, game.Number("push")); // not following yet
        game.Press(Keys::Home);
        game.Run(12);
        BETWEEN(game.Number("push"), 0.3, 0.5);
        BETWEEN(game.Number("speed") * MphPerMps, 2.9, 3.1);
        CHECK(game.Shows("3.0 mph") && game.Shows("Walk"));
        CHECK(game.Get("fake.attitude") == "q104_avallach_friendly_to_all" && game.Get("fake.immortal") == "AIM_Invulnerable" && game.Number("stamina") == 100);
        game.Belt(6);
        game.Run(12);
        BETWEEN(game.Number("speed") * MphPerMps, 8.2, 8.7);
        CHECK(game.Get("fake.sprinting") == false && game.Get("fake.walkToggle") == false);
        game.Belt(9);
        game.Run(12);
        CHECK(game.Get("fake.sprinting") == true);
        BETWEEN(game.Number("speed") * MphPerMps, 13.1, 13.9);
        game.Belt(2);
        game.Run(12);
        CHECK(game.Get("fake.sprinting") == false);
        BETWEEN(game.Number("speed") * MphPerMps, 1.9, 2.1);
        // Normal controls while the belt is stopped.
        game.Belt(0);
        game.Run(2);
        CHECK(game.Number("push") == 0 && game.Number("speed") == 0 && game.Number("rate()") == 1 && game.Get("fake.walkToggle") == true);
        CHECK(game.Get("fake.immortal") == "AIM_Invulnerable");
        game.Press(Keys::End);
        CHECK(game.Get("fake.attitude") == "player" && game.Get("fake.immortal") == "AIM_None");
        CHECK(!game.Shows("mph"));
        CHECK(game.received.find(R"("begin_session")") != std::string::npos && game.received.find(R"("end_session")") != std::string::npos);
        // Never anything about the belt.
        CHECK(game.received.find("speed") == std::string::npos);
    }
}

TEST("The player steers with the camera and the keys")
{
    FakeGame game;
    game.Do("fake.cameraYaw = 90"); // west
    game.Belt(3);
    game.Press(Keys::Home);
    game.Run(10);
    CHECK(game.Number("x") < -8);
    BETWEEN(game.Number("y"), -1.5, 1.5);
    game.Do("fake.stickX = 1"); // to the right of that, at the belt's speed
    game.Run(10);
    CHECK(game.Number("y") > 8);
    BETWEEN(game.Number("speed") * MphPerMps, 2.9, 3.1);
}

TEST("Leaves the game alone in menus, scenes and other windows, on a horse, and when the signal is lost")
{
    FakeGame game;
    game.Belt(3);
    game.Press(Keys::Home);
    auto walks = [&] { game.Run(0.3); return game.Number("push") > 0; };
    CHECK(walks());
    for (auto [stops, goes] : { std::pair("fake.menu = true", "fake.menu = false"), { "fake.paused = true", "fake.paused = false" }, { "fake.scene = true", "fake.scene = false" }, { "fake.horse = true", "fake.horse = false" },
             { "fake.state = 'Swimming'", "fake.state = 'Exploration'" }, { "fake.dead = true", "fake.dead = false" }, { "fake.fading = true", "fake.fading = false" }, { "fake.overlay = true", "fake.overlay = false" } })
    {
        game.Do(stops);
        if (walks()) FAIL(stops);
        CHECK(game.Number("rate()") == 1);
        game.Do(goes);
        if (!walks()) FAIL(goes);
    }
    game.input.focused = false;
    CHECK(!walks());
    game.input.focused = true;
    CHECK(walks());
    game.server.Say(R"({"speed_mps":1.3,"stale":true})" "\n");
    Pause(0.1);
    game.Do("fake.frame() fake.step(0.016)");
    EQUAL(0.0, game.Number("push"));
}

TEST("A loaded game starts without us, and without what we had changed")
{
    FakeGame game;
    game.Belt(3);
    game.Press(Keys::Home);
    game.Run(2);
    CHECK(game.Get("fake.saved.unhurt") == true && game.Get("fake.saved.friendly") == true);
    // The save was made while we were walking.
    game.Do("fake.load({ unhurt = true, friendly = true })");
    game.Run(0.3);
    CHECK(game.Number("push") == 0 && game.Get("fake.immortal") == "AIM_None" && game.Get("fake.attitude") == "player" && game.Number("rate()") == 1);
    game.Press(Keys::Home);
    game.Run(0.3);
    CHECK(game.Number("push") > 0 && game.Get("fake.immortal") == "AIM_Invulnerable");
    // An older one: what others have changed stays.
    game.Do("fake.immortal = 'AIM_Unconscious' fake.load({})");
    game.Run(0.3);
    CHECK(game.Get("fake.immortal") == "AIM_Unconscious");
    game.Do("fake.mainMenu = true");
    game.Run(0.3);
    CHECK(!game.Shows("mph"));
}

static const char* Straight = R"({"Name":"Test walk","World":"novigrad","StartPoint":{"X":100,"Y":50,"Z":0},"WayPointList":[{"X":160,"Y":50,"Z":0,"Routed":false,"CloseByRange":5},{"X":160,"Y":120,"Z":0,"Routed":false,"CloseByRange":5}]})";

TEST("Walks a course on autopilot from the menu, and says when it is finished")
{
    FakeGame game("", "Z:/missing", Straight);
    game.Menu({ "Courses", "Test walk" });
    game.Run(3);
    BETWEEN(game.Number("x"), 99, 101);
    BETWEEN(game.Number("yaw"), -91, -89); // east
    game.Press(Keys::Delete);
    game.Belt(6);
    game.Press(Keys::Home);
    game.Run(8);
    if (!game.Shows("Autopilot   Test walk   1/2")) FAIL(game.Get("fake.drawn").dump() + game.Get("fake.x").dump());
    CHECK(game.Number("dots") > 0); // the goal
    BETWEEN(game.Number("y"), 46, 54);
    game.Run(40);
    BETWEEN(game.Number("x"), 154, 166);
    CHECK(game.Number("y") > 114);
    CHECK(game.received.find(R"("end_lap")") != std::string::npos);
    CHECK(!game.Shows("Autopilot"));
}

TEST("Finds a course that was saved while the game runs")
{
    FakeGame game;
    game.Menu({ "Courses" });
    for (int i = 0; i < 2; i++) game.Press(Keys::Num0);
    Files::Write(game.folder / Folder::Courses / "new.json", Straight);
    game.Menu({ "Courses", "Test walk" });
    game.Run(3);
    BETWEEN(game.Number("x"), 99, 101);
}

TEST("Courses and places belong to a land")
{
    FakeGame game("", "Z:/missing", Straight);
    game.Do("fake.land = 'dlc\\\\bob\\\\data\\\\levels\\\\bob\\\\bob.w2w'");
    game.Menu({ "Courses", "1 more in other lands" });
    for (int i = 0; i < 2; i++) game.Press(Keys::Num0);
    game.Menu({ "Places", "The Mill" });
    game.Run(3);
    BETWEEN(game.Number("y"), 899, 901);
    EQUAL(1.0, game.Number("asked"));
    game.Do("fake.land = 'levels\\\\skellige\\\\skellige.w2w' fake.signs = { { 'some_village', 'RoadSign', 70, 80, 90 } }");
    game.Run(0.5);
    game.Menu({ "Places", "some village" }); // it has no name in the game's texts
    game.Run(3);
    BETWEEN(game.Number("x"), 69, 71);
    BETWEEN(game.Number("yaw"), -91, -89);
    EQUAL(2.0, game.Number("asked"));
}

std::filesystem::path RealGame();
std::shared_ptr<const WalkMap> RealMap(const std::string& world);

TEST("Walks through the real Velen to a waypoint on the map")
{
    if (!std::filesystem::exists(RealGame() / "bin/x64_dx12/witcher3.exe")) SKIP("set WITCHER3_DIR to the game's folder");
    auto map = RealMap("novigrad");
    // From somewhere on a road to about a mile away.
    std::mt19937 random(5);
    int from = 0, to = 0;
    while (map->KindAt(from) != WalkMap::Kind::Road || map->KindAt(to) != WalkMap::Kind::Road || !map->Connected(from, to) || map->Island(from) < 100000 || std::abs((map->At(from) - map->At(to)).Flat() - 1200) > 300)
        from = int(random() % unsigned(map->Count())), to = int(random() % unsigned(map->Count()));
    FakeGame game("", RealGame());
    // The ground is flat here, which does not matter.
    game.Do(std::format("fake.x, fake.y, fake.floor, fake.pin = {}, {}, {}, {{ {}, {} }}", map->At(from).x, map->At(from).y, map->At(from).z, map->At(to).x, map->At(to).y));
    game.Press(Keys::Delete);
    game.Belt(8.5);
    game.Press(Keys::Home);
    double fastest = 0;
    for (int i = 0; i < 400 && !game.Shows("to go"); i++) game.Run(0.05), Pause(0.1);
    CHECK(game.Shows("To your map marker") && game.Number("dots") > 5);
    for (int i = 0; i < 1500 && game.Shows("Autopilot"); i++)
        game.Run(0.5, [&] {
            if (auto now = game.Number("speed"); now > fastest) fastest = now;
        });
    BETWEEN(std::hypot(game.Number("x") - map->At(to).x, game.Number("y") - map->At(to).y), 0, 12);
    BETWEEN(fastest * MphPerMps, 12, 15);
    EQUAL(0.0, game.Number("jumps")); // it did not get stuck
}

TEST("Looks around on autopilot and walks straight on")
{
    const char* course = R"({"Name":"Long","World":"novigrad","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":2000,"Z":0,"Routed":false,"CloseByRange":5}]})";
    FakeGame game("[CAMERA]\nLookAround=True\nLookAtSights=False\nLookEvery=10\nLookHold=3\n", "Z:/missing", course);
    game.Menu({ "Courses", "Long" });
    game.Press(Keys::Delete);
    game.Belt(5);
    game.Press(Keys::Home);
    double side = 0, up = -90, off = 0;
    game.Run(200, [&] { side = std::max(side, std::abs(game.Number("look()"))), up = std::max(up, game.Number("cameraPitch")), off = std::max(off, std::abs(game.Number("x"))); });
    BETWEEN(side, 38, 46);
    BETWEEN(up, 9, 12.5);
    BETWEEN(off, 0, 1);
    auto glance = [&] { for (int i = 0; i < 600 && std::abs(game.Number("look()")) < 30; i++) game.Run(0.1); CHECK(std::abs(game.Number("look()")) >= 30); };
    // The player's mouse comes first, for some seconds.
    glance();
    game.Do("fake.mouse = 1");
    game.Run(0.5);
    game.Do("fake.mouse = 0 before = fake.cameraYaw");
    game.Run(3);
    BETWEEN(game.Get("fake.cameraYaw - before").get<double>(), -0.5, 0.5);
    game.Run(6);
    BETWEEN(game.Number("look()"), -3, 3); // behind him again
    // In scenes and without the autopilot the camera is the game's.
    for (auto [stops, goes] : { std::pair("fake.scene = true", "fake.scene = false"), { "fake.menu = true", "fake.menu = false" } })
    {
        glance();
        game.Do(stops);
        game.Run(0.05);
        CHECK(game.Get("fake.wantedYaw == nil") == true);
        game.Do(goes);
    }
    game.Press(Keys::Delete);
    game.Run(0.1);
    CHECK(game.Get("fake.wantedYaw == nil") == true);
}

TEST("Looks at a signposted place only if it can be seen")
{
    for (bool blocked : { false, true })
    {
        // North along the road, with the crossroads to the right.
        FakeGame game("[CAMERA]\nLookAround=True\nLookEvery=10\nLookHold=3\n", "Z:/missing", R"({"Name":"Past","World":"novigrad","StartPoint":{"X":260,"Y":-60,"Z":0},"WayPointList":[{"X":260,"Y":3000,"Z":0,"Routed":false,"CloseByRange":5}]})");
        game.Do(std::format("fake.blocked = {} for i = 2, 30 do fake.signs[i] = {{ 'sign' .. i, 'RoadSign', 300, i * 60, 0 }} end", blocked));
        game.Menu({ "Courses", "Past" });
        game.Press(Keys::Delete);
        game.Belt(4);
        game.Press(Keys::Home);
        game.Run(200);
        auto log = Files::Read(game.folder / Folder::Autopilot).value_or("");
        CHECK((log.find("looking at ") != std::string::npos) == !blocked);
    }
}

TEST("Finds a way around when it is stuck")
{
    FakeGame game("", "Z:/missing", R"({"Name":"Wall","World":"novigrad","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":60,"Z":0,"Routed":false,"CloseByRange":5}]})");
    game.Menu({ "Courses", "Wall" });
    game.mayPrint = true;
    game.Do("fake.wall = 20 fake.noNear = true"); // it does not see the wall coming
    game.Press(Keys::Delete);
    game.Belt(4);
    game.Press(Keys::Home);
    game.Run(70);
    CHECK(Files::Read(game.folder / Folder::Autopilot)->find("the way around has ") != std::string::npos);
    CHECK(game.Number("y") > 50 && game.Number("jumps") == 1);
}

static const char* North = R"({"Name":"North","World":"novigrad","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":60,"Z":0,"Routed":false,"CloseByRange":5}]})";

TEST("Walks around a wall that it sees coming, without getting stuck")
{
    FakeGame game("", "Z:/missing", North);
    game.Menu({ "Courses", "North" });
    game.Do("fake.wall = 20");
    game.Press(Keys::Delete);
    game.Belt(4);
    game.Press(Keys::Home);
    game.Run(40);
    auto log = Files::Read(game.folder / Folder::Autopilot).value_or("");
    CHECK(log.find("something is in the way") != std::string::npos && log.find("not getting anywhere") == std::string::npos);
    CHECK(game.Number("y") > 50 && game.Number("jumps") == 1);
}

TEST("Walks around people and beasts without touching them")
{
    for (double mph : { 1.0, 3.0, 6.0, 9.0 })
        for (auto [who, people] : { std::pair("someone in the way", "{ 0, 25, 0.4 }"), { "a horse across the road", "{ 0.5, 25, 0.8, horse = true }" }, { "two who talk", "{ -0.5, 25, 0.4 }, { 0.6, 25.2, 0.4 }" },
                 { "someone who comes towards us", "{ 0.1, 45, 0.4, 0, -1.2 }" }, { "someone slower", "{ 0, 6, 0.4, 0, 0.25 }" }, { "one after the other", "{ 0.2, 20, 0.4 }, { -0.4, 25, 0.4 }, { 0.3, 30, 0.4 }" } })
        {
            FakeGame game("", "Z:/missing", North);
            game.Menu({ "Courses", "North" });
            game.Run(3);
            game.Do(std::format("fake.people = {{ {} }}", people));
            game.Press(Keys::Delete);
            game.Belt(mph);
            game.Press(Keys::Home);
            double aside = 0;
            for (int i = 0; i < 1000 && game.Number("y") < 53; i++) game.Run(0.2, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
            auto wrong = std::format("{} at {} mph: y {:.1f}, up to {:.1f} m aside, touched {}, {} jumps", who, mph, game.Number("y"), aside, game.Get("fake.touches or 0").dump(), game.Number("jumps") - 1);
            if (game.Number("y") < 53 || game.Get("fake.touches or 0") != 0 || aside > 3.5 || game.Number("jumps") != 1) FAIL(wrong);
        }
}

TEST("Looks around a little in each frame, also in a crowd")
{
    FakeGame game("", "Z:/missing", North);
    game.Menu({ "Courses", "North" });
    game.Run(3);
    game.Do("for i = 1, 40 do fake.people[i] = { 5 + i % 8, i / 2, 0.4 } end fake.wall = 30");
    game.Press(Keys::Delete);
    game.Belt(4);
    game.Do("fake.mostAsks = 0");
    game.Press(Keys::Home);
    game.Run(8);
    CHECK(game.Number("looks") >= 3);
    BETWEEN(game.Number("mostAsks"), 1, 5);
}

TEST("Walks straight up and down stairs, and still sees a wall there")
{
    for (double slope : { 0.5, -0.5, 0.7 })
        for (double mph : { 3.0, 9.0 })
        {
            FakeGame game("", "Z:/missing", North);
            game.Menu({ "Courses", "North" });
            game.Run(3);
            game.Do(std::format("fake.slope = {} fake.floor = 0", slope));
            game.Press(Keys::Delete);
            game.Belt(mph);
            game.Press(Keys::Home);
            double aside = 0;
            for (int i = 0; i < 60 && game.Number("y") < 25; i++) game.Run(0.2, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
            CHECK(game.Number("y") > 12);
            BETWEEN(aside, 0, 0.3);
            CHECK(Files::Read(game.folder / Folder::Autopilot)->find("something is in the way") == std::string::npos);
            game.Do("fake.wall = fake.y + 10");
            game.Run(8);
            CHECK(Files::Read(game.folder / Folder::Autopilot)->find("something is in the way") != std::string::npos);
        }
}

TEST("Walks straight on when nobody is in the way, and when it cannot find out")
{
    for (auto what : { "fake.people = { { 3, 25, 0.4 }, { -2.5, 30, 0.4 }, { 0, 24, 0, dead = true } }", "fake.noNear = true" })
    {
        FakeGame game("", "Z:/missing", North);
        game.Menu({ "Courses", "North" });
        game.Run(3);
        game.mayPrint = true;
        game.Do(what);
        game.Press(Keys::Delete);
        game.Belt(4);
        game.Press(Keys::Home);
        double aside = 0;
        game.Run(14, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
        CHECK(game.Number("y") > 20);
        if (what[5] == 'p') BETWEEN(game.Number("looks"), 5, 9); // in 14 s: looking makes the game slower
        BETWEEN(aside, 0, 0.3);
        CHECK((game.Get("fake.printed").get<std::string>().find("cannot see") != std::string::npos) == (what[5] == 'n'));
    }
}

TEST("Puts the player back when the ground loads late")
{
    FakeGame game;
    game.Do("fake.falls = true");
    game.Menu({ "Places", "Crossroads" });
    game.Run(8);
    BETWEEN(game.Number("jumps"), 3, 4);
    BETWEEN(game.Number("x"), 299, 301);
}

TEST("Tells the bridge the slope of the ground")
{
    FakeGame game("[INCLINE]\nControl=True\nDryRun=True\n");
    game.Do("fake.slope = 0.06");
    game.Belt(3);
    game.Press(Keys::Home);
    game.Run(1);
    Pause(0.2);
    game.Run(1);
    auto at = game.received.rfind(R"("slope_pct":)");
    CHECK(at != std::string::npos);
    BETWEEN(std::atof(game.received.c_str() + at + 12), 5.9, 6.1);
}

TEST("The menu changes settings, takes new keys and pasted text")
{
    FakeGame game;
    game.Menu({ "Options", "Can't be hurt" });
    CHECK(Files::Read(game.folder / Folder::Settings)->find("CannotBeHurt=False") != std::string::npos);
    CHECK(game.Shows("Can't be hurt") && game.Shows("Off"));
    for (int i = 0; i < 2; i++) game.Press(Keys::Num0);
    game.Menu({ "Options", "Keys", "Autopilot" });
    CHECK(game.Shows("Press a key..."));
    game.Press(Keys::Find("K"));
    CHECK(Files::Read(game.folder / Folder::Settings)->find("AutopilotKey=K") != std::string::npos);
    for (int i = 0; i < 3; i++) game.Press(Keys::Num0);
    game.input.copied = "nonsense";
    game.Menu({ "Bridge", "Treadmill address" });
    CHECK(game.Shows("Not valid"));
    game.input.copied = "aa:bb:cc:dd:ee:0f";
    game.Press(Keys::Num5);
    CHECK(game.Shows("AA:BB:CC:DD:EE:0F"));
    CHECK(Files::Read(game.folder / BridgeConfig::FileName)->find("AA:BB:CC:DD:EE:0F") != std::string::npos);
    for (int i = 0; i < 2; i++) game.Press(Keys::Num0);
    game.Menu({ "World", "Weather" });
    CHECK(game.Get("fake.weather").get<std::string>().starts_with("WT_"));
    game.Press(Keys::Num2);
    game.Press(Keys::Num6);
    EQUAL(9.0, game.Number("hour"));
}

TEST("Stops for good after an error, and undoes its changes")
{
    for (bool inPlugin : { false, true })
    {
        FakeGame game;
        game.Belt(3);
        game.Press(Keys::Home);
        game.Run(1);
        CHECK(game.Number("push") > 0);
        if (inPlugin)
        {
            CHECK(game.runner->Tick("nonsense").find("stopped because of an error") != std::string::npos);
            game.Run(0.1);
        }
        else
        {
            game.Do("fake.broken = true fake.frame() fake.broken = false");
            CHECK(!game.Get("fake.printed").get<std::string>().empty());
            game.Do("fake.step(0.016)");
        }
        CHECK(game.Number("push") == 0 && game.Number("rate()") == 1);
        CHECK(game.Get("fake.immortal") == "AIM_None" && game.Get("fake.attitude") == "player");
    }
}
