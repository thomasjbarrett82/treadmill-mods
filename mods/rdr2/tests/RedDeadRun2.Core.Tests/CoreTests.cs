using System;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using RedDeadRun2.Core;
using Xunit;

public class CoreTests
{
    const string Good = "{\"t\":1735249200123,\"speed_mps\":1.61,\"distance_m\":42,\"incline_pct\":2.0,\"source\":\"ifit\",\"belt_moving\":true,\"stale\":false}";

    [Fact]
    public void Parses_a_full_line_and_nulls()
    {
        var t = Telemetry.Parse(Good)!;
        Assert.Equal((1.61, 42.0, 2.0, false), (t.SpeedMps, t.DistanceM!.Value, t.InclinePct!.Value, t.Stale));
        Assert.Null(Telemetry.Parse("{\"speed_mps\":0,\"distance_m\":null,\"stale\":true}")!.DistanceM);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("null")]
    [InlineData("{\"speed_mps\":1.6")]
    [InlineData("{\"speed_mps\":1.6}")]
    [InlineData("{\"speed_mps\":-1,\"stale\":false}")]
    [InlineData("{\"speed_mps\":99,\"stale\":false}")]
    [InlineData("{\"speed_mps\":\"fast\",\"stale\":false}")]
    public void Rejects_bad_lines(string line) => Assert.Null(Telemetry.Parse(line));

    [Fact]
    public void Gaits_follow_the_users_definition()
    {
        var p = new PaceSelector();
        foreach (var (mph, gait) in new[] {
            (0.5, Gait.Walk), (3.1, Gait.Walk), (3.2, Gait.Jog), (3.1, Gait.Walk), (7.9, Gait.Jog),
            (8.0, Gait.Sprint), (7.9, Gait.Jog), (12.0, Gait.Sprint), (0.0, Gait.Stopped), (2.0, Gait.Walk) })
        {
            p.Update(mph);
            Assert.Equal(gait, p.Gait);
        }
    }

    static readonly SpeedCurve Smooth = new(new[] { (0.25, 0.0), (0.5, 1.5), (1.0, 3.0), (1.25, 4.5), (1.5, 7.0), (2.0, 10.0), (3.0, 15.0) });

    [Fact]
    public void Walking_is_exact_and_faster_gaits_are_never_in_slow_motion()
    {
        var p = new PaceSelector { Curve = Smooth };
        foreach (double mph in new[] { 1.5, 2.0, 2.7, 3.0 })
        {
            p.Update(mph);
            Assert.Equal(mph, p.GameMps * PaceSelector.MphPerMps, 3);
        }
        p.Update(0.5);
        Assert.Equal(0.5f, p.Blend); // the slowest that moves
        foreach (var (mph, game) in new[] { (4.1, 7.0), (7.9, 9.0), (8.0, 12.0), (12.0, 15.0), (16.0, 15.0) })
        {
            p.Update(mph);
            Assert.Equal(game, p.GameMps * PaceSelector.MphPerMps, 3);
        }
        double before = 0;
        for (double mph = 0.1; mph < 16; mph += 0.1)
        {
            p.Update(mph);
            Assert.True(p.GameMps >= before - 0.0001);
            before = p.GameMps;
        }
    }

    [Fact]
    public void Where_the_game_jumps_a_walk_stays_a_walk()
    {
        var p = new PaceSelector { Curve = new SpeedCurve(new[] { (1.0, 3.0), (1.25, 3.0), (1.5, 11.0), (3.0, 13.0) }) };
        p.Update(3);
        Assert.Equal(1f, p.Blend);
        p.Update(3.1);
        Assert.Equal(1.5f, p.Blend);
    }

    [Fact]
    public void Speed_curve_survives_the_settings_file()
    {
        Assert.Equal("0.5:1.50 1:3.00 1.25:4.50 1.5:7.00 2:10.00 3:15.00", Smooth.ToString());
        Assert.Equal(Smooth.ToString(), SpeedCurve.Parse(Smooth.ToString())!.ToString());
        foreach (string bad in new[] { "", "1", "1:x", "9:3", "1:-2", "1:0", "1:NaN" }) Assert.Null(SpeedCurve.Parse(bad));
    }

    [Fact]
    public void Gait_does_not_flicker_at_a_threshold()
    {
        var p = new PaceSelector();
        foreach (var (mph, gait) in new[] {
            (3.16, Gait.Jog), (3.14, Gait.Jog), (3.12, Gait.Walk), (3.14, Gait.Walk),
            (7.95, Gait.Sprint), (7.94, Gait.Sprint), (7.92, Gait.Jog), (7.94, Gait.Jog) })
        {
            p.Update(mph);
            Assert.Equal(gait, p.Gait);
        }
    }

    [Fact]
    public void Reads_the_protocol_samples()
    {
        // Shared with the bridge's tests: see protocol/README.md.
        var lines = System.IO.File.ReadAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "samples", "telemetry.jsonl")).Select(Telemetry.Parse).ToList();
        Assert.Equal(new[] { 1.61, 3.576, 0 }, lines.Select(l => l!.SpeedMps));
        Assert.Equal(new double?[] { 42, 1234, null }, lines.Select(l => l!.DistanceM));
        Assert.Equal(new double?[] { 2, 2.5, null }, lines.Select(l => l!.InclinePct));
        Assert.Equal(new[] { false, false, true }, lines.Select(l => l!.Stale));
        Assert.Equal(new[] { false, true, false }, lines.Select(l => l!.CanIncline));
        Assert.Equal(new[] { "connected", "connected", "reconnecting" }, lines.Select(l => l!.Status));
        Assert.Equal(new double?[] { null, 812.5, 812.5 }, lines.Select(l => l!.SessionM));
        Assert.Equal((340.2, 2.75, 2.5), (lines[1]!.SessionS!.Value, lines[1]!.SlopePct, lines[1]!.PracticePct!.Value));
        Assert.StartsWith("Activity saved", lines[2]!.Notice);
    }

    static bool Eventually(Func<bool> condition, int ms = 5000)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < ms) { if (condition()) return true; Thread.Sleep(10); }
        return condition();
    }

    [Fact]
    public void Client_reads_goes_stale_and_reconnects()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        using var client = new BridgeClient(((IPEndPoint)server.LocalEndpoint).Port);
        void Send(TcpClient to, string text) => to.GetStream().Write(Encoding.UTF8.GetBytes(text), 0, text.Length);

        using (var peer = server.AcceptTcpClient())
        {
            Assert.True(Eventually(() => client.Send("hello")));
            Assert.Equal("hello", new System.IO.StreamReader(peer.GetStream()).ReadLine());
            Send(peer, "damaged\n" + Good.Substring(0, 20));
            Thread.Sleep(50);
            Assert.Null(client.Current);
            Send(peer, Good.Substring(20) + "\n");
            Assert.True(Eventually(() => client.Current?.SpeedMps == 1.61));
            Send(peer, Good.Replace("false", "true") + "\n");
            Assert.True(Eventually(() => client.Current == null));
            Send(peer, Good + "\n");
            Assert.True(Eventually(() => client.Current != null));
            var silent = Stopwatch.StartNew(); // still connected, but nothing arrives
            Assert.True(Eventually(() => client.Current == null));
            Assert.InRange(silent.ElapsedMilliseconds, 1500, 2600);
        }
        using (var peer = server.AcceptTcpClient())
        {
            Send(peer, Good + "\n");
            Assert.True(Eventually(() => client.Current != null));
        }
        Assert.True(Eventually(() => client.Current == null, 500)); // dropped: at once
        using (server.AcceptTcpClient()) // reconnected, but nothing sent: the old speed must not return
        {
            Assert.True(Eventually(() => client.Connected));
            Assert.Null(client.Current);
        }
        server.Stop();
    }

    [Fact]
    public void Session_says_everything_again_after_a_reconnect()
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); // decimal commas
        try
        {
            int connection = 0;
            var sent = new System.Collections.Generic.List<string>();
            var session = new BridgeSession(m => { if (connection == 0) return false; sent.Add(m); return true; }, () => connection);
            void Update(double strength = 1) => session.Update(InclineMode.On, strength, 0, 6.5);
            session.Begin(true, -19.10637, -169.87095);
            Update();
            Assert.False(session.WantsMove);
            connection = 1;
            Update();
            Update();
            const string incline = "{\"cmd\":\"incline\",\"mode\":\"on\",\"strength\":1,\"min_pct\":0,\"max_pct\":6.5}";
            Assert.Equal(2, sent.Count);
            Assert.Equal(incline, sent[0]);
            Assert.Matches("^{\"cmd\":\"begin_session\",\"id\":\"[0-9a-f]{32}\",\"record\":true,\"origin_lat\":-19.10637,\"origin_long\":-169.87095}$", sent[1]);
            string begin = sent[1];
            sent.Clear();
            Update(0.5);
            Update(0.5);
            Assert.Equal(new[] { incline.Replace("\"strength\":1", "\"strength\":0.5") }, sent);
            Thread.Sleep(120);
            Assert.True(session.WantsMove);
            session.Move(1.5, -2, 3, null);
            Assert.False(session.WantsMove);
            Assert.Equal("{\"cmd\":\"move\",\"x\":1.5,\"y\":-2,\"z\":3,\"slope_pct\":null}", sent[1]);
            connection = 0;
            Update();
            sent.Clear();
            connection = 2;
            Update();
            Assert.Equal(new[] { incline, begin }, sent); // the same id, so that the walk goes on
            connection = 0;
            session.Discard(); // cannot be sent now
            sent.Clear();
            connection = 3;
            Update();
            Assert.Equal(new[] { "{\"cmd\":\"discard_activity\"}", incline, begin.Replace("true", "false") }, sent);
            sent.RemoveAt(0);
            session.End();
            session.End();
            session.Begin(false, 0, 0); // a second walk on the same connection
            Update();
            Assert.Equal("{\"cmd\":\"end_session\"}", sent[2]);
            Assert.Contains("\"record\":false", sent[4]);
        }
        finally { Thread.CurrentThread.CurrentCulture = culture; }
    }

    [Fact]
    public void Disposing_during_a_connect_is_safe()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        for (int i = 0; i < 300; i++)
        {
            var client = new BridgeClient(((IPEndPoint)server.LocalEndpoint).Port);
            Thread.SpinWait(i * 100);
            client.Dispose(); // an escaped exception would end the test run
        }
        Thread.Sleep(200);
        server.Stop();
    }

    sealed class BridgeFactAttribute : FactAttribute
    {
        public BridgeFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GTRUN_TEST_PORT") == null) Skip = "Set GTRUN_TEST_PORT to the port of a bridge running with --sim.";
        }
    }

    [BridgeFact]
    public void Reads_the_real_bridge()
    {
        int port = int.Parse(Environment.GetEnvironmentVariable("GTRUN_TEST_PORT"));
        using var client = new BridgeClient(port);
        Assert.True(Eventually(() => client.Current is { SpeedMps: > 0.1 }, 10000));
        Assert.True(client.Current!.CanIncline); // --sim always allows it
        var session = new BridgeSession(client.Send, () => client.Connection);
        session.Begin(false, 0, 0);
        Assert.True(Eventually(() =>
        {
            session.Update(InclineMode.On, 1, 0, 6);
            if (session.WantsMove) session.Move(1, 2, 3, 30);
            return client.Current is { InclinePct: > 0, SessionM: > 0, SlopePct: > 1 };
        }, 20000));
        session.End();
        Assert.True(Eventually(() => client.Current is { SessionM: null, InclinePct: 0 }));
    }

    [Fact]
    public void Ini_reads_values_and_reports_bad_ones()
    {
        var ini = IniFile.Parse("\uFEFF; note\r\n[Main]\r\nUnits = metric\r\nHud=maybe\r\nPort=99999\r\nScale=1.5\r\nKey=7\r\n");
        Assert.Equal(Units.Metric, ini.Choice("MAIN.units", Units.Imperial));
        Assert.Equal(1.5, ini.Number("MAIN.Scale", 1, 0, 2));
        Assert.True(ini.Flag("MAIN.Hud", true));
        Assert.Equal(47800, ini.Whole("MAIN.Port", 47800, 1, 65535));
        Assert.Equal(Units.Imperial, ini.Choice("MAIN.Key", Units.Imperial));
        Assert.True(ini.Flag("MAIN.Missing", true));
        Assert.Equal(3, ini.Problems.Count);
    }

    [Fact]
    public void Ini_write_replaces_the_file()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString(), "a.ini");
        IniFile.Write(path, "one");
        IniFile.Write(path, "two");
        Assert.Equal("two", System.IO.File.ReadAllText(path));
        Assert.Single(System.IO.Directory.GetFiles(System.IO.Path.GetDirectoryName(path)!));
        System.IO.Directory.Delete(System.IO.Path.GetDirectoryName(path)!, true);
    }

    [Fact]
    public void Text_uses_the_chosen_units()
    {
        Assert.Equal("4.0 mph", UnitText.Speed(1.788, Units.Imperial));
        Assert.Equal("15:00 /mi", UnitText.Pace(1.78816, Units.Imperial));
        Assert.Equal("6.4 km/h", UnitText.Speed(1.788, Units.Metric));
        Assert.Equal("-- /km", UnitText.Pace(0, Units.Metric));
        Assert.Equal("1:00:05", UnitText.Duration(3605));
        Assert.Equal("1.00 mi", UnitText.Distance(1609.344, Units.Imperial));
    }
}
