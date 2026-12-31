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
    std::uint32_t forward = 0, sprint = 0;
    int turned = 0;
    bool focused = true;
    std::string copied;
    bool Focused() const override { return focused; }
    bool Down(std::uint32_t key) const override { return pressed.contains(key) || key == forward || key == sprint; }
    void Hold(std::uint32_t f, std::uint32_t s) override { forward = f, sprint = s; }
    void Turn(int counts) override { turned += counts; }
    std::string Clipboard() const override { return copied; }
};

static void Push(lua_State* lua, const Json& j)
{
    if (j.is_string()) lua_pushstring(lua, j.get<std::string>().c_str());
    else if (j.is_boolean()) lua_pushboolean(lua, j.get<bool>());
    else if (j.is_number()) lua_pushnumber(lua, j.get<double>());
    else if (j.is_array() || j.is_object())
    {
        lua_newtable(lua);
        int i = 0;
        for (auto& [key, value] : j.items())
        {
            Push(lua, value);
            if (j.is_array()) lua_rawseti(lua, -2, ++i);
            else lua_setfield(lua, -2, key.c_str());
        }
    }
    else lua_pushnil(lua);
}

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
    std::string received;
    bool mayPrint = false;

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
        lua_setglobal(lua, "CyberRun_Tick");
        lua_newtable(lua);
        lua_pushcfunction(lua, [](lua_State* l) { lua_pushstring(l, Pull(l, 1).dump().c_str()); return 1; });
        lua_setfield(lua, -2, "encode");
        lua_pushcfunction(lua, [](lua_State* l) { Push(l, Json::parse(lua_tostring(l, 1))); return 1; });
        lua_setfield(lua, -2, "decode");
        lua_setglobal(lua, "json");
        Do("package.path = [[" LUA_SCRIPTS "/?.lua;" TESTS "/?.lua]] require('fakegame') require('init') events.onInit()");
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
            Do(std::format("fake.forward, fake.sprint = {}, {} fake.turn[2] = {} fake.turn[1] = fake.turn[1] or 0 fake.step({})", input.forward != 0, input.sprint != 0, std::exchange(input.turned, 0), Frame));
            Do(std::format("fake.drawn = {{}} events.onUpdate({}) events.onDraw()", Frame));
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
                auto menu = Json::parse(runner->Tick(LastState())).value("menu", Json());
                CHECK(!menu.is_null());
                found = menu["lines"][menu["selected"].get<size_t>()]["title"] == title;
                if (!found) Press(Keys::Num2);
            }
            if (!found) FAIL(std::string("not in the menu: ") + title);
            Press(Keys::Num5);
        }
    }
    std::string LastState()
    {
        return Get("json.encode((function() local s = require('game').look(0) s.overlay = false return s end)())").get<std::string>();
    }
};

TEST("Walks, jogs and sprints at the belt's pace, and stops with it")
{
    for (bool toggles : { false, true })
    {
        FakeGame game;
        game.Do(std::format("fake.sprintSwitch = {} fake.real = 0.93", toggles));
        game.Run(0.5);
        CHECK(game.Shows("CyberRun loaded"));
        EQUAL(0u, game.input.forward);
        game.Belt(3);
        game.Run(0.5);
        EQUAL(0u, game.input.forward); // not following yet
        game.Press(Keys::Home);
        game.Run(10);
        EQUAL(Keys::W, game.input.forward);
        EQUAL(0u, game.input.sprint);
        BETWEEN(game.Number("speed") * MphPerMps, 2.9, 3.1);
        CHECK(game.Shows("3.0 mph") && game.Shows("Walk"));
        CHECK(game.Get("fake.invisible") == true && game.Get("fake.god") == true && game.Number("stamina") == 100);
        game.Do("fake.carHits()");
        EQUAL(0.0, game.Number("knocked")); // stays up
        game.Belt(6);
        game.Run(10);
        BETWEEN(game.Number("speed") * MphPerMps, 8.2, 8.7);
        CHECK(game.Get("fake.sprinting") == false);
        game.Belt(9);
        game.Run(10);
        CHECK(game.Get("fake.sprinting") == true);
        BETWEEN(game.Number("speed") * MphPerMps, 13.1, 13.9);
        game.Belt(6);
        double slowest = 99;
        game.Run(1.5, [&] { slowest = std::min(slowest, game.Number("speed") * MphPerMps); });
        CHECK(game.Get("fake.sprinting") == false); // jogs again, without stopping for it
        CHECK(slowest > 6);
        game.Belt(9);
        game.Run(5);
        CHECK(game.Get("fake.sprinting") == true);
        game.Belt(2);
        game.Run(10);
        CHECK(game.Get("fake.sprinting") == false);
        BETWEEN(game.Number("speed") * MphPerMps, 1.9, 2.1);
        // Normal controls while the belt is stopped.
        game.Belt(0);
        game.Run(2);
        CHECK(game.input.forward == 0 && game.input.sprint == 0 && game.Number("speed") == 0 && game.Number("top()") == 3.5);
        CHECK(game.Get("fake.invisible") == true);
        game.Press(Keys::End);
        CHECK(game.Get("fake.invisible") == false && game.Get("fake.god") == false);
        game.Do("fake.carHits()");
        EQUAL(1.0, game.Number("knocked")); // the game's own way again
        CHECK(!game.Shows("mph"));
        CHECK(game.received.find(R"("begin_session")") != std::string::npos && game.received.find(R"("end_session")") != std::string::npos);
        // Never anything about the belt.
        CHECK(game.received.find("speed") == std::string::npos);
    }
}

TEST("Lets go of the keys in menus, scenes and other windows, and when the signal is lost")
{
    FakeGame game;
    game.Belt(3);
    game.Press(Keys::Home);
    auto walks = [&] { game.Run(0.3); return game.input.forward != 0; };
    CHECK(walks());
    for (auto [stops, goes] : { std::pair("fake.menu = true", "fake.menu = false"), { "fake.scene = 4", "fake.scene = 1" }, { "fake.workspot = true", "fake.workspot = false" }, { "events.onOverlayOpen()", "events.onOverlayClose()" } })
    {
        game.Do(stops);
        if (walks()) FAIL(stops);
        game.Do(goes);
        if (!walks()) FAIL(goes);
    }
    game.input.focused = false;
    CHECK(!walks());
    game.input.focused = true;
    CHECK(walks());
    // A game that is loaded starts without us.
    game.Do("fake.preGame = true fake.modifiers = {}");
    CHECK(!walks());
    game.Do("fake.preGame = false fake.god = true");
    CHECK(!walks());
    CHECK(game.Get("fake.god") == false && game.Number("top()") == 3.5);
    game.Press(Keys::Home);
    CHECK(walks());
    game.server.Say(R"({"speed_mps":1.3,"stale":true})" "\n");
    Pause(0.1);
    game.Do("events.onUpdate(0.016)");
    EQUAL(0u, game.input.forward);
}

static const char* Straight = R"({"Name":"Test walk","StartPoint":{"X":100,"Y":50,"Z":0},"WayPointList":[{"X":160,"Y":50,"Z":0,"Routed":false,"CloseByRange":5},{"X":160,"Y":120,"Z":0,"Routed":false,"CloseByRange":5}]})";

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
    CHECK(game.Get("fake.dots or 0").get<int>() > 0); // the goal
    BETWEEN(game.Number("y"), 46, 54);
    game.Run(40);
    BETWEEN(game.Number("x"), 154, 166);
    CHECK(game.Number("y") > 114);
    CHECK(game.received.find(R"("end_lap")") != std::string::npos);
    CHECK(!game.Shows("Autopilot"));
}

std::filesystem::path RealGame();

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

TEST("Walks through the real city to a pin on the map")
{
    if (!std::filesystem::exists(RealGame() / "bin/x64/Cyberpunk2077.exe")) SKIP("set CYBERPUNK_DIR to the game's folder");
    FakeGame game("", RealGame());
    // From the Afterlife to Kabuki Market. The ground is flat here, which does not matter.
    game.Do("fake.x, fake.y, fake.floor, fake.pin = -1467.9, 1059.3, 20, { -1157.7, 2011.5 }");
    game.Press(Keys::Delete);
    game.Belt(8.5);
    game.Press(Keys::Home);
    double fastest = 0;
    for (int i = 0; i < 100 && !game.Shows("to go"); i++) game.Run(0.05), Pause(0.1);
    CHECK(game.Shows("To your map marker") && game.Get("fake.dots or 0").get<int>() > 0);
    for (int i = 0; i < 800 && game.Shows("Autopilot"); i++)
        game.Run(0.5, [&] {
            if (auto now = game.Get("fake.speed").get<double>(); now > fastest) fastest = now;
        });
    BETWEEN(std::hypot(game.Number("x") + 1157.7, game.Number("y") - 2011.5), 0, 12);
    BETWEEN(fastest * MphPerMps, 12, 15);
    CHECK(game.Number("paths") <= 2 && game.Number("jumps") == 0); // it did not get stuck
}

TEST("Looks around on autopilot and walks straight on")
{
    const char* course = R"({"Name":"Long","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":2000,"Z":0,"Routed":false,"CloseByRange":5}]})";
    const char* settings = "[CAMERA]\nLookAround=True\nLookAtSights=False\nLookEvery=10\nLookHold=3\n";
    for (bool follows : { false, true })
    {
        FakeGame game(settings, "Z:/missing", course);
        game.Menu({ "Courses", "Long" });
        game.Do(std::format("fake.followsCamera = {}", follows));
        game.Press(Keys::Delete);
        game.Belt(5);
        game.Press(Keys::Home);
        double side = 0, up = 0, off = 0;
        bool told = false;
        game.Run(200, [&] {
            side = std::max(side, std::abs(game.Number("lookYaw"))), up = std::max(up, game.Number("lookPitch")), off = std::max(off, std::abs(game.Number("x")));
            told |= game.Shows("Looking around is off");
        });
        BETWEEN(side, 40, 45.1);
        if (follows)
        {
            // Then it is not safe, and stops by itself.
            CHECK(told);
            game.Run(3);
            game.Run(30, [&] { EQUAL(0.0, game.Number("lookYaw")); });
            continue;
        }
        CHECK(!told);
        BETWEEN(up, 18, 20.1);
        BETWEEN(off, 0, 1);
        auto glance = [&] { for (int i = 0; i < 400 && std::abs(game.Number("lookYaw")) < 30; i++) game.Run(0.1); CHECK(std::abs(game.Number("lookYaw")) >= 30); };
        // The player's mouse brings the view back, and so do menus, scenes and the end of the autopilot.
        glance();
        game.Do("fake.act('CameraMouseX', 5)"); // that is us
        game.Run(0.1);
        CHECK(std::abs(game.Number("lookYaw")) > 20);
        game.Do("fake.act('CameraMouseY', 2)");
        game.Run(2.5);
        EQUAL(0.0, game.Number("lookYaw"));
        glance();
        game.Do("fake.menu = true");
        game.Run(0.05);
        EQUAL(0.0, game.Number("lookYaw"));
        game.Do("fake.menu = false");
        glance();
        game.Do("fake.scene = 4");
        game.Run(0.05);
        EQUAL(0.0, game.Number("lookYaw"));
        game.Do("fake.scene = 1");
        glance();
        game.Press(Keys::Delete);
        game.Run(2.5);
        EQUAL(0.0, game.Number("lookYaw"));
    }
}

TEST("Looks at a landmark only if it can be seen")
{
    for (bool blocked : { false, true })
    {
        // North along the street, with Arasaka Tower to the right.
        FakeGame game("[CAMERA]\nLookAround=True\nLookEvery=10\n", "Z:/missing", R"({"Name":"Tower","StartPoint":{"X":-2000,"Y":-400,"Z":0},"WayPointList":[{"X":-2000,"Y":3000,"Z":0,"Routed":false,"CloseByRange":5}]})");
        game.Do(std::format("fake.blocked = {}", blocked));
        game.Menu({ "Courses", "Tower" });
        game.Press(Keys::Delete);
        game.Belt(4);
        game.Press(Keys::Home);
        game.Run(150);
        auto log = Files::Read(game.folder / Folder::Autopilot).value_or("");
        CHECK((log.find("looking at ") != std::string::npos) == !blocked);
    }
}

TEST("Asks the game for a way around when it is stuck")
{
    FakeGame game("", "Z:/missing", R"({"Name":"Wall","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":60,"Z":0,"Routed":false,"CloseByRange":5}]})");
    game.Menu({ "Courses", "Wall" });
    game.Do("fake.wall = 20");
    game.Press(Keys::Delete);
    game.Belt(4);
    game.Press(Keys::Home);
    game.Run(70);
    CHECK(game.Number("paths") >= 1);
    CHECK(game.Number("y") > 50);
}

TEST("Waits while the game takes no keys, without hopping ahead or turning wildly afterwards")
{
    FakeGame game("", "Z:/missing", R"({"Name":"Wall","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":600,"Z":0,"Routed":false,"CloseByRange":5}]})");
    game.Menu({ "Courses", "Wall" });
    game.Press(Keys::Delete);
    game.Belt(3);
    game.Press(Keys::Home);
    game.Run(8);
    game.Do("fake.yaw = 20"); // so that it has learnt the mouse
    game.Run(5);
    double jumps = game.Number("jumps"), y = game.Number("y");
    game.Do("fake.deaf = true");
    game.Run(50);
    EQUAL(jumps, game.Number("jumps"));
    BETWEEN(game.Number("y") - y, 0, 1);
    CHECK(game.Shows("does not react to keys"));
    game.Do("fake.deaf = false");
    double wild = 0;
    game.Run(8, [&] { wild = std::max(wild, std::abs(game.Number("yaw"))); });
    CHECK(game.Number("y") > y + 5);
    BETWEEN(wild, 0, 9);
    CHECK(!game.Shows("does not react to keys"));
    CHECK(Files::Read(game.folder / Folder::Autopilot)->find("not getting anywhere") == std::string::npos);
}

static constexpr auto Crossing = R"({"Name":"Crossing","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":60,"Z":0,"Routed":false,"CloseByRange":5}]})";

TEST("Walks around a car on the crossing without getting stuck")
{
    for (double mph : { 1.0, 3.0, 5.0, 9.0 })
        for (auto car : { "{ -2.3, 2.3, 25, 27 }", "{ -1, 3.6, 25, 27 }", "{ -1, 1, 23, 27.6 }" }) // across the way, not in the middle, along it
        {
            FakeGame game("", "Z:/missing", Crossing);
            game.Menu({ "Courses", "Crossing" });
            game.Run(3);
            game.Do(std::format("fake.car = {}", car));
            game.Press(Keys::Delete);
            game.Belt(mph);
            game.Press(Keys::Home);
            double aside = 0;
            for (int i = 0; i < 1000 && game.Number("y") < 53; i++) game.Run(0.2, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
            auto wrong = std::format("{} at {} mph: y {:.1f}, up to {:.1f} m aside, touched {}, {} jumps", car, mph, game.Number("y"), aside, game.Get("fake.touches or 0").dump(), game.Number("jumps") - 1);
            if (game.Number("y") < 53 || game.Get("fake.touches or 0").get<int>() > (mph > 8 ? 12 : 0) || aside > 6 || game.Number("jumps") != 1) FAIL(wrong);
            CHECK(Files::Read(game.folder / Folder::Autopilot)->find("something is in the way (Vehicle)") != std::string::npos);
        }
}

TEST("Steps aside for people on the pavement, and not far")
{
    struct Case { const char* name; const char* people; };
    for (double mph : { 2.0, 3.5, 6.0, 9.0 })
        for (auto [name, people] : { Case{ "standing", "{ x = 0, y = 25, vx = 0, vy = 0 }" }, Case{ "coming", "{ x = 0.2, y = 50, vx = 0, vy = -1.4 }" }, Case{ "slower", "{ x = 0, y = 12, vx = 0, vy = 0.4 }" },
                 Case{ "a pair", "{ x = -0.5, y = 50, vx = 0, vy = -1.4 }, { x = 0.5, y = 50, vx = 0, vy = -1.4 }" }, Case{ "one after the other", "{ x = 0, y = 20, vx = 0, vy = 0 }, { x = 1, y = 28, vx = 0, vy = 0 }, { x = -1, y = 36, vx = 0, vy = 0 }" } })
        {
            FakeGame game("", "Z:/missing", Crossing);
            game.Menu({ "Courses", "Crossing" });
            game.Run(3);
            game.Do(std::format("fake.people = {{ {} }}", people));
            game.Press(Keys::Delete);
            game.Belt(mph);
            game.Press(Keys::Home);
            double aside = 0;
            for (int i = 0; i < 400 && game.Number("y") < 53; i++) game.Run(0.2, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
            if (game.Number("y") < 53 || game.Number("bumps") > 0 || aside > 3) FAIL(std::format("{} at {} mph: y {:.1f}, up to {:.1f} m aside, {} bumps", name, mph, game.Number("y"), aside, game.Number("bumps")));
            CHECK(Files::Read(game.folder / Folder::Autopilot)->find("something is in the way (someone)") != std::string::npos);
        }
}

TEST("Walks straight on when a crowd fills the way, when people are out of the way, and when it cannot see them")
{
    for (auto what : { "for x = -12, 12 do fake.people[x + 13] = { x = x * 0.8, y = 10, vx = 0, vy = 0 } end", "fake.people = { { x = 2, y = 10, vx = 0, vy = 0 }, { x = -2, y = 40, vx = 0, vy = -1.4 } }", "fake.noPeople = true" })
    {
        FakeGame game("", "Z:/missing", Crossing);
        game.Menu({ "Courses", "Crossing" });
        game.Run(3);
        game.Do(what);
        game.mayPrint = true;
        game.Press(Keys::Delete);
        game.Belt(4);
        game.Press(Keys::Home);
        double aside = 0;
        game.Run(12, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
        CHECK(game.Number("y") > 15);
        BETWEEN(aside, 0, what[0] == 'f' && what[1] == 'o' ? 3 : 0.3);
        CHECK((game.Get("fake.printed").get<std::string>().find("cannot see people") != std::string::npos) == (std::string(what).find("noPeople") != std::string::npos));
    }
}

TEST("The view stays calm while V steps through a crowd, and follows a corner")
{
    double swing[2] = {}, fastest[2] = {}, bumps[2] = {};
    for (int smooth : { 0, 1 })
    {
        FakeGame game(std::format("[CAMERA]\nSmoothCamera={}\n", smooth ? "True" : "False"), "Z:/missing",
            R"({"Name":"Corner","StartPoint":{"X":0,"Y":0,"Z":0},"WayPointList":[{"X":0,"Y":80,"Z":0,"Routed":false,"CloseByRange":3},{"X":60,"Y":80,"Z":0,"Routed":false,"CloseByRange":3}]})");
        game.Menu({ "Courses", "Corner" });
        game.Run(3);
        // Every few metres someone else, to one side or the other, and most of them come our way.
        game.Do("for i = 1, 24 do fake.people[i] = { x = (i * 7 % 5 - 2) * 0.5, y = 8 + i * 5, vx = 0, vy = i % 3 == 0 and 0 or -1.2 } end");
        game.Press(Keys::Delete);
        game.Belt(3.5);
        game.Press(Keys::Home);
        game.Run(2);
        // What the screen shows: the body turns after the mod has set the view.
        double set = game.Number("lookYaw"), last = game.Number("yaw") + set;
        for (int i = 0; i < 400 && game.Number("y") < 70; i++)
            game.Run(0.2, [&] {
                double shown = game.Number("yaw") + set, rate = std::abs(shown - last) / FakeGame::Frame;
                swing[smooth] += std::abs(shown - last), fastest[smooth] = std::max(fastest[smooth], rate);
                last = shown, set = game.Number("lookYaw");
            });
        bumps[smooth] = game.Number("bumps");
        for (int i = 0; i < 100 && game.Number("x") < 25; i++) game.Run(0.2);
        CHECK(game.Number("x") >= 25);
        BETWEEN(std::abs(Angle::Difference(game.Number("yaw") + game.Number("lookYaw"), -90)), 0, 12); // it looks along the new street
        game.Belt(0);
        game.Run(3);
        EQUAL(0.0, game.Number("lookYaw")); // in line again for the player's mouse
    }
    std::printf("swing %.0f -> %.0f degrees, fastest %.0f -> %.0f a second, bumps %.0f -> %.0f\n", swing[0], swing[1], fastest[0], fastest[1], bumps[0], bumps[1]);
    CHECK(swing[1] < swing[0] * 0.5 && fastest[1] < fastest[0] * 0.5);
}

TEST("Walks straight along a wall, up and down slopes, and when it cannot find out what is in the way")
{
    for (auto what : { "fake.car = { 0.9, 3, -5, 80 }", "fake.slope = 0.5", "fake.slope = -0.5", "fake.noNear = true" })
    {
        FakeGame game("", "Z:/missing", Crossing);
        game.Menu({ "Courses", "Crossing" });
        game.Run(3);
        game.Do(what);
        game.mayPrint = true;
        game.Press(Keys::Delete);
        game.Belt(4);
        game.Press(Keys::Home);
        double aside = 0;
        game.Run(10, [&] { aside = std::max(aside, std::abs(game.Number("x"))); });
        CHECK(game.Number("y") > 15);
        BETWEEN(aside, 0, 0.3);
        CHECK((game.Get("fake.printed").get<std::string>().find("cannot see") != std::string::npos) == (what[5] == 'n'));
    }
}

TEST("Puts the player back when the ground loads late")
{
    FakeGame game;
    game.Do("fake.falls = true");
    game.Menu({ "Places", Place::All()[0].name.data() });
    game.Run(8);
    BETWEEN(game.Number("jumps"), 3, 4);
    BETWEEN(game.Number("x"), Place::All()[0].at.x - 1, Place::All()[0].at.x + 1);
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
    CHECK(game.Get("fake.weather") == "24h_weather_sunny");
    game.Press(Keys::Num2);
    game.Press(Keys::Num6);
    EQUAL(9.0, game.Number("hour"));
}

TEST("Stops for good after an error, and undoes its changes")
{
    FakeGame game;
    game.Belt(3);
    game.Press(Keys::Home);
    game.Run(1);
    CHECK(game.input.forward);
    game.Do("fake.scene = 'nonsense' events.onUpdate(0.016)");
    CHECK(!game.Get("fake.printed").get<std::string>().empty());
    CHECK(game.Number("top()") == 3.5 && game.Get("fake.invisible") == false);
}
