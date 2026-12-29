#include <cstdlib>
#include <fstream>
#include <map>
#include <set>
#include <thread>

#include <WinSock2.h>
#include <nlohmann/json.hpp>

#include "Core/BridgeClient.h"
#include "Core/BridgeConfig.h"
#include "Core/BridgeHost.h"
#include "Core/BridgeSession.h"
#include "TempFolder.h"
#include "Test.h"

using namespace SkyRun;

static bool Eventually(const std::function<bool()>& condition, double seconds = 15)
{
    Stopwatch clock;
    while (clock.Seconds() < seconds)
    {
        if (condition()) return true;
        std::this_thread::sleep_for(std::chrono::milliseconds(20));
    }
    return condition();
}
static void Pause(double seconds) { std::this_thread::sleep_for(std::chrono::duration<double>(seconds)); }

static std::string Plain(const std::filesystem::path& file)
{
    auto text = Files::Read(file).value_or("");
    std::erase(text, '\r');
    return text;
}

TEST("Config changes keep the rest of the file")
{
    TempFolder folder;
    auto file = folder / BridgeConfig::FileName;
    Files::Write(file, "# note\r\naddress = \"AA:BB:CC:DD:EE:FF\"  # from `ifit scan`\r\nema_s = 1.0   # smooth\r\n\r\n[incline]\r\n# MOVES\r\nenabled = false\r\nactivation_code = \"\"  # secret\r\nmax_pct = 10.0\r\n");
    BridgeConfig config(file);
    CHECK(config.Address() == "AA:BB:CC:DD:EE:FF" && config.Smoothing() == 1 && config.SignalLostAfter() == 2 && !config.InclineEnabled() && !config.HasActivationCode());
    CHECK(config.SetAddress("11:22:33:44:55:66") && config.SetSmoothing(0.5) && config.SetStopKey("f8") && config.SetInclineEnabled(true) && config.SetActivationCode("00ff") && config.SetIncline({}, 6, {}));
    CHECK(config.StopKey() == "f8" && config.InclineEnabled() && config.HasActivationCode() && config.InclineMax() == 6);
    EQUAL("# note\n"
          "address = \"11:22:33:44:55:66\"  # from `ifit scan`\n"
          "ema_s = 0.5   # smooth\n"
          "panic_key = \"f8\"\n\n"
          "[incline]\n# MOVES\nenabled = true\nactivation_code = \"00ff\"  # secret\nmax_pct = 6.0\nmin_pct = 0.0\nreset_pct = 0.0\n",
        Plain(file));
}

TEST("A failed save leaves no copy of the code behind")
{
    TempFolder folder;
    auto file = folder / BridgeConfig::FileName;
    Files::Write(file, "ema_s = 1.0\n");
    HANDLE open = CreateFileW(file.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    bool saved = BridgeConfig(file).SetActivationCode("00ff");
    CloseHandle(open);
    CHECK(!saved);
    EQUAL(1, int(std::distance(std::filesystem::directory_iterator(folder.path), {})));
    EQUAL("ema_s = 1.0\n", Plain(file));
}

TEST("The config can start from nothing")
{
    TempFolder folder;
    auto file = folder / BridgeConfig::FileName;
    BridgeConfig config(file);
    CHECK(config.Address().empty() && config.StopKey() == "end" && config.InclineMax() == 10);
    CHECK(config.SetInclineEnabled(true) && config.SetSmoothing(2)); // must go above the section
    CHECK(config.InclineEnabled() && config.Smoothing() == 2);
    CHECK(Plain(file).starts_with("ema_s = 2.0"));
}

TEST("Incline limits stay in order")
{
    using D = std::optional<double>;
    struct Case { D min, max, reset; double low, high, rest; };
    for (auto& c : { Case{ 12.0, {}, {}, 12, 12, 12 }, Case{ {}, 0.5, {}, 0.5, 0.5, 0.5 }, Case{ {}, {}, 0.0, 0, 6, 0 }, Case{ {}, {}, 9.0, 1, 9, 9 }, Case{ 3.0, {}, {}, 3, 6, 3 } })
    {
        TempFolder folder;
        auto file = folder / BridgeConfig::FileName;
        Files::Write(file, "[incline]\nmin_pct = 1\nmax_pct = 6\nreset_pct = 2\n");
        BridgeConfig config(file);
        CHECK(config.SetIncline(c.min, c.max, c.reset));
        CHECK(config.InclineMin() == c.low && config.InclineMax() == c.high && config.InclineReset() == c.rest);
    }
}

TEST("Checks addresses and codes")
{
    CHECK(BridgeConfig::IsAddress("aa:BB:cc:DD:ee:0F") && BridgeConfig::IsCode("00Ff"));
    for (auto bad : { "", "AA:BB:CC:DD:EE", "AA:BB:CC:DD:EE:FG", "AA:BB:CC:DD:EE:FF\"" }) CHECK(!BridgeConfig::IsAddress(bad));
    for (auto bad : { "", "0", "xy", "00\"" }) CHECK(!BridgeConfig::IsCode(bad));
}

TEST("Finds the config above the program")
{
    TempFolder folder;
    auto program = folder.path / "a" / "b" / "bridge.exe";
    EQUAL(true, BridgeConfig::PathFor(program) == folder.path / "a" / "b" / BridgeConfig::FileName);
    Files::Write(folder / BridgeConfig::FileName, "");
    EQUAL(true, BridgeConfig::PathFor(program) == folder / BridgeConfig::FileName);
}

TEST("Says everything again after a lost connection")
{
    std::vector<std::string> sent;
    int connection = 0;
    BridgeSession session([&](const std::string& m) { if (connection) sent.push_back(m); return connection != 0; }, [&] { return connection; });
    session.Begin(true, -19.10637, -169.87095);
    session.Update(InclineMode::Off, 1, 0, 6);
    CHECK(sent.empty() && !session.WantsMove());
    connection = 1;
    session.Update(InclineMode::Off, 1, 0, 6);
    session.Update(InclineMode::Off, 1, 0, 6);
    EQUAL(size_t(2), sent.size());
    std::string begin = sent[1];
    session.Update(InclineMode::On, 1, 0, 6);
    EQUAL(size_t(3), sent.size());
    connection = 2;
    session.Update(InclineMode::On, 1, 0, 6);
    EQUAL(size_t(5), sent.size());
    EQUAL(begin, sent[4]); // the same id
    Pause(0.11);
    CHECK(session.WantsMove());
    session.Move(1.5, -2, 0, std::nullopt);
    EQUAL(R"({"cmd":"move","x":1.5,"y":-2,"z":0,"slope_pct":null})", sent[5]);
    CHECK(!session.WantsMove());
    connection = 0;
    session.Discard();
    connection = 3;
    session.Update(InclineMode::On, 1, 0, 6);
    EQUAL(R"({"cmd":"discard_activity"})", sent[6]);
    CHECK(sent[8].contains(R"("record":false)"));
    session.End();
    session.End();
    EQUAL(R"({"cmd":"end_session"})", sent.back());
    EQUAL(size_t(10), sent.size());
}

TEST("Sends the same fields as the protocol's samples")
{
    std::map<std::string, std::set<std::string>> allowed;
    std::ifstream file(SAMPLES "/requests-accepted.jsonl");
    for (std::string line; std::getline(file, line);)
    {
        auto j = nlohmann::json::parse(line);
        for (auto& [key, value] : j.items()) allowed[j["cmd"]].insert(key);
    }
    std::set<std::string> said;
    BridgeSession session([&](const std::string& m) {
        auto j = nlohmann::json::parse(m);
        said.insert(j["cmd"]);
        std::set<std::string> keys;
        for (auto& [key, value] : j.items()) keys.insert(key);
        CHECK(keys == allowed[j["cmd"]]);
        return true;
    }, [] { return 1; });
    session.Begin(true, 1, 2);
    session.Update(InclineMode::Practice, 1, 0, 6);
    session.Move(1, 2, 3, 4);
    session.EndLap();
    session.Discard();
    session.End();
    EQUAL(size_t(6), said.size());
    EQUAL(allowed.size(), said.size());
}

/// Pretends to be the bridge.
struct Server
{
    SOCKET listener = socket(AF_INET, SOCK_STREAM, 0), client = INVALID_SOCKET;
    int port = 0;
    Server()
    {
        sockaddr_in at{};
        at.sin_family = AF_INET;
        at.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
        int size = sizeof at;
        bind(listener, reinterpret_cast<sockaddr*>(&at), size);
        listen(listener, 5);
        getsockname(listener, reinterpret_cast<sockaddr*>(&at), &size);
        port = ntohs(at.sin_port);
    }
    ~Server() { Drop(); closesocket(listener); }
    void Accept() { client = accept(listener, nullptr, nullptr); }
    void Drop() { if (client != INVALID_SOCKET) closesocket(client); client = INVALID_SOCKET; }
    void Say(const std::string& text) { send(client, text.data(), int(text.size()), 0); }
};
struct Winsock { Winsock() { WSADATA data; WSAStartup(MAKEWORD(2, 2), &data); } ~Winsock() { WSACleanup(); } };

TEST("The client reads, sends, notices silence and reconnects")
{
    Winsock winsock;
    Server server;
    BridgeClient client(server.port);
    CHECK(!client.Send("early") || client.Connected());
    server.Accept();
    CHECK(Eventually([&] { return client.Connected(); }));
    int first = client.Connection();
    server.Say(R"({"speed_mps":1.5,"stale":false,"notice":"Hello"})" "\nnonsense\n" R"({"speed_mps":2.5,"sta)");
    CHECK(Eventually([&] { return client.Current() && client.Current()->speedMps == 1.5; }));
    server.Say(R"(le":false,"notice":"Hello"})" "\n");
    CHECK(Eventually([&] { return client.Current()->speedMps == 2.5; }));
    EQUAL("Hello", client.TakeNotice().value_or(""));
    CHECK(!client.TakeNotice()); // once
    CHECK(client.Send("hi"));
    char buffer[10];
    EQUAL(3, recv(server.client, buffer, 10, 0));
    server.Say(R"({"speed_mps":2.5,"stale":true})" "\n");
    CHECK(Eventually([&] { return !client.Current(); }));
    CHECK(client.Latest());
    // Nothing more: it gives up, and tries again.
    CHECK(Eventually([&] { return !client.Connected(); }, 4));
    server.Drop();
    server.Accept();
    CHECK(Eventually([&] { return client.Connected(); }));
    CHECK(client.Connection() != first && !client.Latest());
}

TEST("Says when the bridge is missing")
{
    TempFolder folder;
    BridgeHost host(1, [&] { return BridgeLaunch{ .program = folder / "none.exe", .output = folder / "bridge.log" }; }, [] { return false; });
    EQUAL("Bridge not running", host.Status());
    host.Start();
    CHECK(Eventually([&] { return host.Status().starts_with("Bridge not found"); }));
}

TEST("Starts, restarts and stops the real bridge")
{
    char* program = nullptr;
    size_t length;
    _dupenv_s(&program, &length, "GTRUN_TEST_BRIDGE");
    if (!program) SKIP("set GTRUN_TEST_BRIDGE to the path of treadmill-bridge.exe");
    std::filesystem::path exe = program;
    free(program);
    Winsock winsock;
    int port;
    {
        Server free;
        port = free.port;
    }
    TempFolder folder;
    auto config = folder / BridgeConfig::FileName;
    Files::Write(config, "");
    std::atomic<bool> simulate = false;
    BridgeClient client(port);
    auto connected = [&] { return client.Connected(); };
    BridgeHost host(port, [&] { return BridgeLaunch{ .program = exe, .config = config, .output = folder.path / "out put" / "bridge.log", .port = port, .simulate = simulate }; }, connected);
    struct Last { BridgeHost& host; ~Last() { host.StopNow(); Pause(1); } } last{ host };

    host.Start(); // no address: says why it stopped
    CHECK(Eventually([&] { return host.Status().starts_with("Bridge: no treadmill address"); }));
    simulate = true;
    host.Start();
    CHECK(Eventually([&] { return client.Current().has_value(); }));
    CHECK(client.TreadmillStatus().starts_with("simulated"));

    // It understands what we say.
    BridgeSession session([&](const std::string& m) { return client.Send(m); }, [&] { return client.Connection(); });
    int connection = client.Connection();
    session.Begin(false, -19.1, -169.8);
    session.Update(InclineMode::Off, 1, 0, 6);
    session.Move(1, 2, 3, std::nullopt);
    CHECK(Eventually([&] { return client.Latest() && client.Latest()->sessionS; }));
    session.EndLap();
    session.Discard();
    session.End();
    Pause(0.5);
    EQUAL(connection, client.Connection()); // it would have disconnected us

    // Stopping at once stops even a bridge that is still starting.
    host.Stop();
    CHECK(Eventually([&] { return !client.Connected() && host.Status() == "Bridge stopped"; }));
    host.Start();
    Pause(0.25);
    host.Stop();
    Pause(3);
    CHECK(!client.Connected());
    EQUAL("Bridge stopped", host.Status());
    host.Start();
    Pause(0.25);
    host.Start(); // no second one, which would say that the port is in use
    CHECK(Eventually([&] { return client.Current().has_value(); }));

    host.FindCode(); // cannot without an address: says so, and starts the bridge again
    std::optional<std::string> notice;
    CHECK(Eventually([&] { return notice || (notice = host.TakeNotice()); }));
    CHECK(notice->starts_with("No activation code: set the treadmill's address first"));
    CHECK(Eventually([&] { return client.Current().has_value(); }));

    host.Restart();
    CHECK(Eventually([&] { return !client.Connected(); }));
    CHECK(Eventually([&] { return client.Current().has_value(); }));
    host.Stop();
    CHECK(Eventually([&] { return !client.Connected() && host.Status() == "Bridge stopped"; }));
}
