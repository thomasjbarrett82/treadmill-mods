using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Treadmill.Bridge.Tests;

public sealed class GameServerTests : IDisposable
{
    sealed class FakeSource : ISource
    {
        public readonly List<object> Calls = [];
        public string Status => "test";
        public void Start() { }
        public Task<bool> StopAsync() => Task.FromResult(true);
        public bool CodeRefused { get; set; }
        public void RequestIncline(double pct) => Calls.Add(pct);
        public void ResetIncline() => Calls.Add("reset");
    }

    readonly SpeedTracker tracker = new(0, 2);
    readonly FakeSource source = new();
    readonly List<TcpClient> games = [];
    GameServer server;
    double now;

    public GameServerTests() => server = NewServer(source);

    readonly string folder = Path.Combine(Path.GetTempPath(), "bridge test " + Guid.NewGuid());
    GameSession session = null!;

    GameServer NewServer(ISource? incline)
    {
        session = new GameSession(tracker, () => now, folder, incline, new InclineConfig { Enabled = true, MaxPct = 6 }, () => new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc).AddSeconds(now));
        return new GameServer(0, tracker, () => now, session);
    }

    const string Begin = "{\"cmd\":\"begin_session\",\"id\":\"a\",\"record\":true}\n", InclineOn = "{\"cmd\":\"incline\",\"mode\":\"on\"}\n";
    static string Move(double slope) => $"{{\"cmd\":\"move\",\"x\":1,\"y\":2,\"z\":3,\"slope_pct\":{slope}}}\n";

    /// Walks at 2 m/s up a slope.
    void Walk(TcpClient game, double seconds, double slope = 5)
    {
        for (double end = now + seconds; now < end; now += 0.5)
        {
            tracker.Update(new Sample(now, 7.2, 2, (long)(now * 2), 0, 500 + now));
            Send(game, Move(slope));
            Thread.Sleep(1);
            server.Update(2);
        }
        Pump(speed: 2);
    }

    TcpClient Connect()
    {
        int before = server.Clients;
        var game = new TcpClient("127.0.0.1", server.Port) { ReceiveTimeout = 2000 };
        games.Add(game);
        Pump(() => server.Clients > before);
        return game;
    }

    /// Runs the server until something is true, or for a moment.
    void Pump(Func<bool>? until = null, double speed = 0)
    {
        for (int i = 0; i < (until == null ? 10 : 600); i++)
        {
            server.Update(speed);
            if (until?.Invoke() == true) return;
            Thread.Sleep(5);
        }
        Assert.Null(until);
    }

    static void Send(TcpClient game, string text) => game.GetStream().Write(Encoding.UTF8.GetBytes(text));

    static IEnumerable<string> Samples(string file) => File.ReadLines(Path.Combine("samples", file));

    public void Dispose()
    {
        foreach (var game in games) game.Dispose();
        server.Dispose();
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
    }

    [Fact]
    public void Sends_readings_and_a_last_stale_line()
    {
        var game = Connect();
        tracker.Update(new Sample(now, 3.6, 2, 54, 1.5));
        now += 0.2;
        server.Update(1.23456);
        server.Dispose();
        server.Dispose(); // harmless twice
        var lines = new StreamReader(game.GetStream()).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement).ToList();
        var moving = lines[^2];
        Assert.Equal((1.235, 54, 1.5, false), (moving.GetProperty("speed_mps").GetDouble(), moving.GetProperty("distance_m").GetInt32(), moving.GetProperty("incline_pct").GetDouble(), moving.GetProperty("stale").GetBoolean()));
        Assert.True(lines[^1].GetProperty("stale").GetBoolean() && lines[^1].GetProperty("speed_mps").GetDouble() == 0);
        Assert.True(lines[0].GetProperty("stale").GetBoolean() && lines[0].GetProperty("distance_m").ValueKind == JsonValueKind.Null); // before the first reading

        // Exactly the fields of the protocol, in kind and order.
        foreach (string sample in Samples("telemetry.jsonl"))
            Assert.Equal(JsonDocument.Parse(sample).RootElement.EnumerateObject().Select(p => p.Name), moving.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Survives_a_game_leaving_and_guards_its_port()
    {
        Connect().Dispose();
        for (int i = 0; i < 400 && server.Clients > 0; i++) { now += 1; server.Update(0); Thread.Sleep(5); }
        Assert.Equal(0, server.Clients);
        Assert.Throws<ConfigException>(() => new GameServer(server.Port, tracker, () => now, session));
    }

    [Fact]
    public void Accepts_every_message_of_the_protocol()
    {
        var game = Connect();
        Send(game, "{\"cmd\":\"begin_sess");
        Pump();
        Assert.Null(session.Metres);
        Send(game, "ion\",\"id\":\"a\",\"record\":false}\r\n");
        Pump(() => session.Metres == 0);
        Send(game, string.Join("\n", Samples("requests-accepted.jsonl")) + "\n");
        Pump(() => session.Metres == null); // the last one ends the session
        Assert.Equal(1, server.Clients);
    }

    [Fact]
    public void Follows_the_slope_within_limits_and_puts_it_back_at_the_end()
    {
        var game = Connect();
        Send(game, InclineOn + Begin);
        Walk(game, 60, slope: 50); // the treadmill reports 0 throughout, so it is asked again and again
        Assert.InRange(source.Calls.Count, 5, 7);
        Assert.All(source.Calls, c => Assert.Equal(2.0, c)); // a step at a time
        source.Calls.Clear();
        now += 5;
        tracker.Update(new Sample(now, 7.2, 2, 100, 5.5));
        now += 10;
        tracker.Update(new Sample(now, 7.2, 2, 100, 5.5));
        Send(game, Move(50));
        Pump(speed: 2);
        Assert.Equal([6.0], source.Calls); // the bridge's limit
        now += 11;
        tracker.Update(new Sample(now, 7.2, 2, 100, 0));
        Pump(speed: 2); // the game says nothing any more, as when it is paused
        Assert.Single(source.Calls);
        Send(game, "{\"cmd\":\"end_session\"}\n");
        Pump(() => source.Calls.Count == 2);
        Assert.Equal("reset", source.Calls[1]);
    }

    [Fact]
    public void Records_a_walk_and_survives_a_reconnect()
    {
        var game = Connect();
        Send(game, Begin);
        Walk(game, 40);
        game.Dispose();
        Pump(() => server.Clients == 0);
        now += 5; // less than the ten seconds after which it counts as gone
        game = Connect();
        Send(game, Begin);
        Walk(game, 40);
        Assert.InRange(session.Metres!.Value, 140, 175);
        Assert.True(session.Recording);
        Send(game, "{\"cmd\":\"end_session\"}\n");
        Pump(() => session.Metres == null);
        Assert.StartsWith("Activity saved: 2026-12-", session.Notice);
        Assert.Equal([".fit", ".tcx"], Directory.GetFiles(folder).Select(f => Path.GetExtension(f)!).Order());
        Assert.Contains(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(Directory.GetFiles(folder, "*.tcx").Single()), "<Calories>(\\d+)<"), m => int.Parse(m.Groups[1].Value) is > 50 and < 500); // since the session began
        now += 6;
        Assert.Equal("", session.Notice);
    }

    [Fact]
    public void Saves_the_walk_when_the_game_crashes_or_the_bridge_quits()
    {
        var game = Connect();
        Send(game, Begin);
        Walk(game, 70);
        foreach (string file in Directory.GetFiles(folder)) File.Delete(file); // from saving every minute
        game.Dispose();
        Pump(() => server.Clients == 0);
        now += 11;
        Pump();
        Assert.Null(session.Metres);
        Assert.Equal(2, Directory.GetFiles(folder).Length);

        game = Connect();
        Send(game, Begin);
        Walk(game, 70);
        server.Dispose();
        Assert.Equal(4, Directory.GetFiles(folder).Length);
    }

    [Fact]
    public void Keeps_nothing_of_short_or_discarded_walks()
    {
        var game = Connect();
        Send(game, Begin);
        Walk(game, 30);
        Send(game, "{\"cmd\":\"end_session\"}\n");
        Pump(() => session.Metres == null);
        Assert.False(Directory.Exists(folder));
        Send(game, Begin);
        Walk(game, 70);
        Assert.Equal(2, Directory.GetFiles(folder).Length);
        Send(game, "{\"cmd\":\"discard_activity\"}\n");
        Pump(() => !session.Recording);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.NotNull(session.Metres); // the walk itself goes on
    }

    [Fact]
    public void Disconnects_whoever_sends_anything_else()
    {
        var refused = Samples("requests-refused.jsonl").Select(Encoding.UTF8.GetBytes)
            .Concat([[0xFF, 0xFE], Encoding.UTF8.GetBytes(new string('[', 3000)), Encoding.UTF8.GetBytes(new string(' ', 9000))]).ToList();
        Assert.True(refused.Count > 15);
        foreach (byte[] line in refused)
        {
            var game = Connect();
            game.GetStream().Write([.. line, .. "\n{\"cmd\":\"begin_session\",\"id\":\"b\",\"record\":true}\n"u8]);
            Pump(() => server.Clients == 0);
            Assert.Empty(source.Calls);
            Assert.Null(session.Metres);
        }
    }

    [Fact]
    public void Puts_the_incline_back_ten_seconds_after_the_game_disappears()
    {
        var game = Connect();
        Send(game, InclineOn + Begin);
        Walk(game, 10);
        Assert.NotEmpty(source.Calls);
        source.Calls.Clear();
        game.Dispose();
        Pump(() => server.Clients == 0);
        Connect(); // another program
        now += 9;
        Pump();
        Assert.Empty(source.Calls);
        now += 2;
        Pump();
        now += 20;
        Pump();
        Assert.Equal(["reset"], source.Calls);
    }

    [Fact]
    public void A_new_walk_does_not_begin_with_the_old_slope()
    {
        var game = Connect();
        Send(game, InclineOn + Begin);
        Walk(game, 40, slope: 8);
        Assert.True(session.SlopePct > 7);
        Send(game, "{\"cmd\":\"end_session\"}\n");
        Pump(() => session.Metres == null);
        source.Calls.Clear();
        Send(game, Begin.Replace("\"a\"", "\"b\""));
        Pump(() => session.Metres == 0);
        Walk(game, 30, slope: 0);
        Assert.Empty(source.Calls);
    }

    [Fact]
    public void Discards_a_walk_whose_discard_message_was_lost()
    {
        var game = Connect();
        Send(game, Begin);
        Walk(game, 70);
        Send(game, Begin.Replace("true", "false")); // what the mod says after reconnecting
        Pump(() => !session.Recording);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.True(session.Metres > 0);
    }

    [Fact]
    public void Says_when_the_activation_code_is_refused()
    {
        Assert.True(session.CanIncline);
        source.CodeRefused = true;
        Pump();
        Assert.False(session.CanIncline);
        Assert.StartsWith("The treadmill refused the activation code", session.Notice);
    }

    [Fact]
    public void Without_permission_it_says_so_and_never_asks_for_an_incline()
    {
        server.Dispose();
        server = NewServer(null);
        var game = Connect();
        Send(game, InclineOn + Begin);
        Walk(game, 30);
        Assert.Empty(source.Calls);
        Assert.False(JsonDocument.Parse(new StreamReader(game.GetStream()).ReadLine()!).RootElement.GetProperty("can_incline").GetBoolean());
        Send(game, "{\"cmd\":\"incline\",\"mode\":\"practice\"}\n");
        Walk(game, 30);
        Assert.Equal(5, session.PracticePct);
    }
}
