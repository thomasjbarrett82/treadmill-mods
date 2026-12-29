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
        public Task StopAsync() => Task.CompletedTask;
        public void RequestIncline(double pct) => Calls.Add(pct);
        public void ResetIncline() => Calls.Add("reset");
    }

    readonly SpeedTracker tracker = new(0, 2);
    readonly FakeSource source = new();
    readonly List<TcpClient> games = [];
    GameServer server;
    double now;

    public GameServerTests() => server = NewServer(source);

    GameServer NewServer(ISource? incline) => new(0, tracker, () => now, incline, new InclineConfig { Enabled = true, MaxPct = 6 });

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
        Assert.Throws<ConfigException>(() => new GameServer(server.Port, tracker, () => now));
    }

    [Fact]
    public void Accepts_the_incline_within_limits()
    {
        var game = Connect();
        Send(game, "{\"cmd\":\"set_incl");
        Pump();
        Send(game, "ine\",\"pct\":2.5}\n{\"cmd\":\"set_incline\",\"pct\":50}\r\n{\"cmd\":\"set_incline\",\"pct\":null}\n");
        Pump(() => source.Calls.Count == 3);
        Assert.Equal([2.5, 6.0, "reset"], source.Calls);
        source.Calls.Clear();
        Send(game, string.Join("\n", Samples("requests-accepted.jsonl")) + "\n");
        Pump(() => source.Calls.Count == 3);
        Assert.Equal([2.5, 0.0, "reset"], source.Calls);
        Assert.Equal(1, server.Clients);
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
            game.GetStream().Write([.. line, .. "\n{\"cmd\":\"set_incline\",\"pct\":6}\n"u8]);
            Pump(() => server.Clients == 0);
            Assert.Empty(source.Calls);
        }
    }

    [Fact]
    public void Puts_the_incline_back_ten_seconds_after_the_game_disappears()
    {
        var game = Connect();
        Send(game, "{\"cmd\":\"set_incline\",\"pct\":3}\n");
        Pump(() => source.Calls.Count == 1);
        game.Dispose();
        Pump(() => server.Clients == 0);
        Connect(); // the mod was reloaded, or this is another program
        now += 9;
        Pump();
        Assert.Equal([3.0], source.Calls);
        now += 2;
        Pump();
        now += 20;
        Pump();
        Assert.Equal([3.0, "reset"], source.Calls);
    }

    [Fact]
    public void Without_incline_control_it_reads_nothing_and_says_so()
    {
        server.Dispose();
        server = NewServer(null);
        var game = Connect();
        Send(game, "garbage\n{\"cmd\":\"set_incline\",\"pct\":3}\n");
        now += 1;
        Pump();
        Assert.Equal(1, server.Clients);
        Assert.False(JsonDocument.Parse(new StreamReader(game.GetStream()).ReadLine()!).RootElement.GetProperty("can_incline").GetBoolean());
    }
}
