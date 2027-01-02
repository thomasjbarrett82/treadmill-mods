using Xunit;

namespace Treadmill.Bridge.Tests;

public class InclineFollowerTests
{
    /// Runs a follower against a treadmill that does as asked, at 5 Hz.
    sealed class InclineRig
    {
        public readonly System.Collections.Generic.List<double?> Sent = new();
        public readonly InclineFollower Follower;
        public double Actual, Now, Max = 6;
        public bool Online = true, Lost;

        public InclineRig() => Follower = new InclineFollower(pct =>
        {
            if (!Online) return false;
            Sent.Add(pct);
            if (!Lost) Actual = pct ?? 0;
            return true;
        });

        public void Run(double seconds, double grade, InclineMode mode = InclineMode.On, bool moving = true)
        {
            for (double end = Now + seconds; Now < end; Now += 0.2)
                Follower.Update(Now, 0.2, mode, moving, grade, Actual, 1, 0, Max);
        }
    }

    [Fact]
    public void Incline_is_limited_in_size_step_and_rate()
    {
        var rig = new InclineRig();
        rig.Run(100, 0);
        Assert.Empty(rig.Sent); // flat ground
        var random = new Random(1);
        double before = 0, at = -100;
        for (int i = 0; i < 20000; i++)
        {
            int count = rig.Sent.Count;
            rig.Run(0.1, i < 5000 ? 40 : random.NextDouble() * 200 - 100);
            if (rig.Sent.Count == count) continue;
            Assert.InRange(rig.Actual, 0, 6);
            Assert.InRange(Math.Abs(rig.Actual - before), 0.5, 2);
            Assert.True(rig.Now - at > 2.9);
            (before, at) = (rig.Actual, rig.Now);
            if (i == 4999) Assert.Equal(6, rig.Actual);
        }
        Assert.True(rig.Sent.Count > 10);
        int sent = rig.Sent.Count;
        rig.Run(1, double.NaN);
        Assert.False(double.IsNaN(rig.Follower.GradePct));
        Assert.InRange(rig.Sent.Count, sent, sent + 1);
    }

    [Fact]
    public void Follows_a_hill_within_seconds()
    {
        var rig = new InclineRig();
        rig.Run(60, 0);
        rig.Run(4, 4);
        Assert.InRange(rig.Actual, 2, 4);
        rig.Run(8, 4);
        Assert.Equal(4, rig.Actual);
        rig.Run(4, 0);
        Assert.InRange(rig.Actual, 0, 2);
    }

    [Fact]
    public void A_slope_between_two_steps_does_not_tilt_to_and_fro()
    {
        var rig = new InclineRig();
        rig.Run(30, 2);
        int sent = rig.Sent.Count;
        for (int i = 0; i < 50; i++) rig.Run(6, i % 2 == 0 ? 2.1 : 2.35);
        Assert.Equal(sent, rig.Sent.Count);
    }

    [Fact]
    public void Does_not_repeat_itself_while_the_treadmill_is_on_its_way()
    {
        var rig = new InclineRig { Lost = true };
        rig.Run(30, 2, moving: false); // until the smoothed slope is there
        rig.Run(9, 2);
        Assert.Single(rig.Sent);
    }

    [Fact]
    public void Asks_again_soon_after_it_was_put_back()
    {
        var rig = new InclineRig();
        rig.Run(30, 2, moving: false);
        rig.Run(1, 2);
        rig.Follower.PutBack(); // as when a new session begins
        rig.Run(4, 2);
        Assert.Equal(new double?[] { 2, null, 2 }, rig.Sent);
    }

    [Theory]
    [InlineData(InclineMode.Off)]
    [InlineData(InclineMode.Practice)]
    public void Turning_incline_control_off_puts_the_treadmill_back_once(InclineMode mode)
    {
        var rig = new InclineRig();
        rig.Run(60, 5);
        Assert.Equal(5, rig.Actual);
        rig.Online = false;
        rig.Run(5, 5, mode, moving: false); // even with the belt stopped, and until it gets through
        rig.Online = true;
        int sent = rig.Sent.Count;
        rig.Run(60, 5, mode);
        rig.Follower.PutBack();
        Assert.Equal(new double?[] { null }, rig.Sent.Skip(sent));
    }

    [Fact]
    public void Practice_never_touches_the_treadmill()
    {
        var rig = new InclineRig { Actual = 5 };
        rig.Run(60, 4, InclineMode.Practice);
        Assert.Equal(4, rig.Follower.PracticePct);
        rig.Follower.PutBack();
        rig.Run(10, 4, InclineMode.Off);
        Assert.Empty(rig.Sent);
    }

    [Fact]
    public void Incline_waits_for_the_belt_and_repeats_lost_requests()
    {
        var rig = new InclineRig { Lost = true };
        rig.Run(60, 2, moving: false);
        Assert.Empty(rig.Sent);
        rig.Run(35, 2);
        Assert.InRange(rig.Sent.Count, 3, 4);
        rig.Lost = false;
        rig.Run(40, 2);
        Assert.Equal(2, rig.Actual);
    }
}
