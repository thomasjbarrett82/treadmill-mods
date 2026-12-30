using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using RedDeadRun2.Core;
using Treadmill.Shared;
using Xunit;

public sealed class BridgeTests : IDisposable
{
    readonly string folder = Path.Combine(Path.GetTempPath(), "RedDeadRun2 test " + Guid.NewGuid());

    public BridgeTests() => Directory.CreateDirectory(folder);
    public void Dispose() => Directory.Delete(folder, true);

    string ConfigFile => Path.Combine(folder, BridgeConfig.FileName);

    [Fact]
    public void Config_changes_keep_the_rest_of_the_file()
    {
        File.WriteAllText(ConfigFile, "# note\r\naddress = \"AA:BB:CC:DD:EE:FF\"  # from `ifit scan`\r\nema_s = 1.0   # smooth\r\n\r\n[incline]\r\n# MOVES\r\nenabled = false\r\nactivation_code = \"\"  # secret\r\nmax_pct = 10.0\r\n");
        var config = new BridgeConfig(ConfigFile);
        Assert.Equal(("AA:BB:CC:DD:EE:FF", 1.0, 2.0, false, false), (config.Address, config.Smoothing, config.SignalLostAfter, config.InclineEnabled, config.HasActivationCode));
        config.Address = "11:22:33:44:55:66";
        config.Smoothing = 0.5;
        config.StopKey = "f8";
        config.InclineEnabled = true;
        config.SetActivationCode("00ff");
        config.SetIncline(max: 6);
        Assert.Equal(("f8", true, true, 6.0), (config.StopKey, config.InclineEnabled, config.HasActivationCode, config.InclineMax));
        Assert.Equal("# note\n" +
            "address = \"11:22:33:44:55:66\"  # from `ifit scan`\n" +
            "ema_s = 0.5   # smooth\n" +
            "panic_key = \"f8\"\n\n" +
            "[incline]\n# MOVES\nenabled = true\nactivation_code = \"00ff\"  # secret\nmax_pct = 6.0\nreset_pct = 0.0\nmin_pct = 0.0\n",
            Sorted(File.ReadAllText(ConfigFile)));

        // The two new limits may come in either order.
        static string Sorted(string text) => text.Replace("\r\n", "\n").Replace("min_pct = 0.0\nreset_pct = 0.0\n", "reset_pct = 0.0\nmin_pct = 0.0\n");
    }

    [Fact]
    public void A_failed_save_leaves_no_copy_of_the_code_behind()
    {
        File.WriteAllText(ConfigFile, "ema_s = 1.0\n");
        using (new FileStream(ConfigFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<IOException>(() => new BridgeConfig(ConfigFile).SetActivationCode("00ff"));
        Assert.Equal(new[] { ConfigFile }, Directory.GetFiles(folder));
        Assert.Equal("ema_s = 1.0\n", File.ReadAllText(ConfigFile));
    }

    [Fact]
    public void Config_can_start_from_nothing()
    {
        var config = new BridgeConfig(ConfigFile);
        Assert.Equal(("", "end", 10.0), (config.Address, config.StopKey, config.InclineMax));
        config.InclineEnabled = true;
        config.Smoothing = 2; // must go above the section
        Assert.True(config.InclineEnabled);
        Assert.Equal(2, config.Smoothing);
        Assert.StartsWith("ema_s = 2.0", File.ReadAllText(ConfigFile));
    }

    [Theory]
    [InlineData(12.0, null, null, 12, 12, 12)]
    [InlineData(null, 0.5, null, 0.5, 0.5, 0.5)]
    [InlineData(null, null, 0.0, 0, 6, 0)]
    [InlineData(null, null, 9.0, 1, 9, 9)]
    [InlineData(3.0, null, null, 3, 6, 3)]
    public void Incline_limits_stay_in_order(double? min, double? max, double? reset, double low, double high, double rest)
    {
        File.WriteAllText(ConfigFile, "[incline]\nmin_pct = 1\nmax_pct = 6\nreset_pct = 2\n");
        var config = new BridgeConfig(ConfigFile);
        config.SetIncline(min, max, reset);
        Assert.Equal((low, high, rest), (config.InclineMin, config.InclineMax, config.InclineReset));
    }

    [Fact]
    public void Checks_addresses_and_codes()
    {
        Assert.True(BridgeConfig.IsAddress("aa:BB:cc:DD:ee:0F") && BridgeConfig.IsCode("00Ff"));
        foreach (string bad in new[] { "", "AA:BB:CC:DD:EE", "AA:BB:CC:DD:EE:FG", "AA:BB:CC:DD:EE:FF\"" }) Assert.False(BridgeConfig.IsAddress(bad));
        foreach (string bad in new[] { "", "0", "xy", "00\"" }) Assert.False(BridgeConfig.IsCode(bad));
    }

    [Fact]
    public void Finds_the_config_above_the_program()
    {
        string program = Path.Combine(folder, "a", "b", "bridge.exe");
        Assert.Equal(Path.Combine(folder, "a", "b", BridgeConfig.FileName), BridgeConfig.PathFor(program));
        File.WriteAllText(ConfigFile, "");
        Assert.Equal(ConfigFile, BridgeConfig.PathFor(program));
    }

    [Fact]
    public void Says_when_the_bridge_is_missing()
    {
        using var host = new BridgeHost(1, () => new BridgeLaunch { Program = Path.Combine(folder, "none.exe") }, () => false);
        Assert.Equal("Bridge not running", host.Status);
        host.Start();
        Assert.True(Eventually(() => host.Status.StartsWith("Bridge not found")));
    }

    static bool Eventually(Func<bool> condition, int ms = 15000)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < ms) { if (condition()) return true; Thread.Sleep(20); }
        return condition();
    }

    sealed class ProgramFactAttribute : FactAttribute
    {
        public ProgramFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GTRUN_TEST_BRIDGE") == null) Skip = "Set GTRUN_TEST_BRIDGE to the path of treadmill-bridge.exe.";
        }
    }

    [ProgramFact]
    public void Starts_restarts_and_stops_the_real_bridge()
    {
        var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        int port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        File.WriteAllText(ConfigFile, "");
        bool simulate = false;
        using var client = new BridgeClient(port);
        using var host = new BridgeHost(port, () => new BridgeLaunch
        {
            Program = Environment.GetEnvironmentVariable("GTRUN_TEST_BRIDGE"), Config = ConfigFile, Output = Path.Combine(folder, "out put", "bridge.log"), Port = port, Simulate = simulate,
        }, () => client.Connected);
        try
        {
            host.Start(); // no address: says why it stopped
            Assert.True(Eventually(() => host.Status.StartsWith("Bridge: no treadmill address")), host.Status);

            simulate = true;
            host.Start();
            Assert.True(Eventually(() => client.Current != null), host.Status);
            Assert.StartsWith("simulated", client.TreadmillStatus);

            // Stopping at once stops even a bridge that is still starting.
            host.Stop();
            Assert.True(Eventually(() => !client.Connected && host.Status == "Bridge stopped"), host.Status);
            host.Start();
            Thread.Sleep(250);
            host.Stop();
            Thread.Sleep(3000);
            Assert.False(client.Connected);
            Assert.Equal("Bridge stopped", host.Status);
            host.Start();
            Thread.Sleep(250);
            host.Start(); // no second one, which would say that the port is in use
            Assert.True(Eventually(() => client.Current != null), host.Status);
            Thread.Sleep(1000);
            Assert.DoesNotContain("in use", host.Status);

            host.FindCode(); // cannot without an address: says so, and starts the bridge again
            string? notice = null;
            Assert.True(Eventually(() => (notice ??= host.TakeNotice()) != null));
            Assert.StartsWith("No activation code: set the treadmill's address first", notice);
            Assert.Equal(1, host.Searches);
            Assert.True(Eventually(() => client.Current != null), host.Status);

            // A reloaded mod: finds it running, and can control it.
            using var second = new BridgeHost(port, () => throw new InvalidOperationException("started another"), () => client.Connected);
            second.Start();
            Thread.Sleep(1000);
            Assert.Equal("Bridge not running", second.Status); // it did nothing, so it has nothing to say
            Assert.True(client.Connected);

            host.Restart();
            Assert.True(Eventually(() => !client.Connected));
            Assert.True(Eventually(() => client.Current != null), host.Status);

            second.Stop();
            Assert.True(Eventually(() => !client.Connected && host.Status == "Bridge stopped" && second.Status == "Bridge stopped"), host.Status);
        }
        finally
        {
            host.StopNow();
            Thread.Sleep(1000);
        }
    }
}
