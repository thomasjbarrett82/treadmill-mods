using Xunit;

namespace Treadmill.Bridge.Tests;

public class ConfigTests
{
    [Fact]
    public void The_example_is_valid_and_has_the_defaults()
    {
        var config = Config.Parse(File.ReadAllText("config.example.toml"));
        Assert.Equal(new Config { Address = "AA:BB:CC:DD:EE:FF" }, config);
        Assert.False(config.Incline.Enabled);
        Assert.Equal(new Config(), Config.Parse(""));
    }

    [Fact]
    public void Reads_a_config_of_the_Python_bridge()
    {
        var config = Config.Parse("""
            address = "11:22:33:44:55:66"
            ema_s = 2
            port = 5000
            [pad]
            stick = [[0.22, 0.35], [3.5, 1.0]]
            [keys]
            forward = "w"
            [incline]
            enabled = true
            activation_code = "00Ff"
            max_pct = 6
            """);
        Assert.Equal(("11:22:33:44:55:66", 2.0, 5000, true, 6.0), (config.Address, config.EmaS, config.Port, config.Incline.Enabled, config.Incline.MaxPct));
        Assert.DoesNotContain("00Ff", config.ToString());
    }

    [Theory]
    [InlineData("activation_code = \"x\"")]
    [InlineData("panic_key = \"w\"")]
    [InlineData("stale_s = 0")]
    [InlineData("ema_s = nan")]
    [InlineData("port = 0")]
    [InlineData("port = 99999")]
    [InlineData("port = \"47800\"")]
    [InlineData("address = 5")]
    [InlineData("incline = 5")]
    [InlineData("not toml")]
    [InlineData("[incline]\nenabled = true")]
    [InlineData("[incline]\nenabled = true\nactivation_code = \"xyz\"")]
    [InlineData("[incline]\nenabled = \"no\"")]
    [InlineData("[incline]\nmax_pct = 40")]
    [InlineData("[incline]\nmin_pct = -3")]
    [InlineData("[incline]\nreset_pct = 11")]
    [InlineData("[incline]\nspeed = 5")]
    public void Rejects_bad_settings(string text) => Assert.Throws<ConfigException>(() => Config.Parse(text));

    [Fact]
    public void Never_shows_the_activation_code()
    {
        var e = Assert.Throws<ConfigException>(() => Config.Parse("[incline]\nactivation_code = \"aabb01\" oops"));
        Assert.DoesNotContain("aabb01", e.Message);
        Log.Secret = "AaBb01";
        try { Assert.Equal("ENABLE, payload: '<hidden>'", Log.Hide("ENABLE, payload: 'aabb01'")); }
        finally { Log.Secret = ""; }
    }
}

public class SpeedTests
{
    /// Ticks at 20 Hz with a sample every 0.4 s. Returns the last speed.
    static double Run(SpeedTracker tracker, double start, double seconds, double kph, int mode = 2)
    {
        double speed = 0;
        for (int i = 0; i < (int)(seconds * 20); i++)
        {
            double now = start + i * 0.05;
            if (i % 8 == 0) tracker.Update(new Sample(now, kph, mode));
            speed = tracker.Speed(now);
        }
        return speed;
    }

    [Fact]
    public void Smooths_towards_the_belt_speed()
    {
        var tracker = new SpeedTracker(1, 2);
        Assert.True(tracker.IsStale(0) && tracker.Speed(0) == 0);
        Assert.InRange(Run(tracker, 0, 1.05, 3.6), 0.612, 0.652);
        Assert.InRange(Run(tracker, 1.05, 6, 3.6), 0.99, 1.01);
        Assert.InRange(Run(new SpeedTracker(1, 2), 0, 5, 0.8, Sample.Warmup), 0.21, 0.23); // the slowest belt speed
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(3.2, 3)]
    [InlineData(3.2, 1)]
    [InlineData(3.2, 8)] // the safety key is out
    [InlineData(0, 2)]
    public void A_stopped_belt_counts_at_once(double kph, int mode)
    {
        var tracker = new SpeedTracker(1, 2);
        Run(tracker, 0, 5, 7.2);
        tracker.Update(new Sample(5, kph, mode));
        Assert.Equal(0, tracker.Speed(5));
        tracker.Update(new Sample(5.1, 7.2, 2));
        Assert.True(tracker.Speed(5.1) < 0.5);
    }

    [Fact]
    public void Stops_when_readings_stop()
    {
        var tracker = new SpeedTracker(1, 2);
        Run(tracker, 0, 5, 7.2);
        double last = tracker.Sample!.T;
        Assert.True(tracker.Speed(last + 1.95) > 0);
        Assert.True(tracker.Speed(last + 2.05) == 0 && tracker.IsStale(last + 2.05));
    }

    [Fact]
    public void The_simulation_ramps_pauses_and_loses_contact()
    {
        Assert.Equal((14.5, 2), SimSource.At(30));
        Assert.Equal((0, 3), SimSource.At(61));
        Assert.Equal((3.6, 2), SimSource.At(66));
        Assert.Null(SimSource.At(71));
    }
}
