using System.Collections.Concurrent;
using IFit.Client;
using IFit.Protocol;
using IFit.Tests;
using Xunit;

namespace Treadmill.Bridge.Tests;

/// The incline is the only thing the bridge can move, so these tests try to make it misbehave.
public class InclineTests
{
    static readonly InclineConfig Limits = new() { Enabled = true, ActivationCode = FakeTreadmill.ValidCode, MaxPct = 6 };

    class Plain : ITreadmill
    {
        public int Mode = 2;
        public bool Fail, Closed;
        public int FailNext;
        public double Now;
        public readonly ConcurrentQueue<double> Writes = new();

        public Task ConnectAsync(CancellationToken stop) => Task.CompletedTask;
        public async Task<Sample> ReadAsync()
        {
            await Task.Delay(5);
            return new Sample(Clocks.Real(), 3.2, Mode, 1, Now);
        }
        public Task DisconnectAsync() { Closed = true; return Task.CompletedTask; }
    }

    sealed class Tilting : Plain, IInclineTreadmill
    {
        public async Task<double> SetInclineAsync(double pct)
        {
            Assert.False(Closed);
            Writes.Enqueue(pct);
            await Task.Yield();
            if (Fail || FailNext-- > 0) throw new TimeoutException();
            return Now = pct;
        }
    }

    static TreadmillSource Running(ITreadmill treadmill, double gap = 0, double resetPct = 0, Clock? clock = null)
    {
        var source = new TreadmillSource(() => treadmill, _ => { }, clock ?? Clocks.Real, resetPct) { ReconnectDelayS = 0, InclineGapS = gap, ResetGapS = gap };
        source.Start();
        return source;
    }

    static Task Writes(Plain treadmill, params double[] expected) => Wait.UntilAsync(() => treadmill.Writes.SequenceEqual(expected));

    static (FakeTreadmill, IFitBleClient) Real(string? code)
    {
        var fake = new FakeTreadmill();
        return (fake, new IFitBleClient(fake, code, FakeTreadmill.FastOptions));
    }

    static Dictionary<int, string> State(FakeTreadmill fake) => fake.Values.ToDictionary(v => v.Key, v => Convert.ToHexString(v.Value));

    [Theory]
    [InlineData(3, 3)]
    [InlineData(99, 6)]
    [InlineData(-5, 0)]
    public async Task Only_a_limited_incline_reaches_the_treadmill(double asked, double sent)
    {
        var (fake, client) = Real(FakeTreadmill.ValidCode);
        fake.Set("Incline", 1);
        fake.Set("Kph", 3.2);
        var treadmill = new InclineTreadmill(client, 3, Limits, Clocks.Real);
        await treadmill.ConnectAsync(default);
        var before = State(fake);
        Assert.Equal(sent, await treadmill.SetInclineAsync(asked));
        Assert.Equal(sent, fake.Get("Incline"));
        int incline = Characteristics.ByName["Incline"].Id;
        Assert.Equal(before.Where(v => v.Key != incline).OrderBy(v => v.Key), State(fake).Where(v => v.Key != incline).OrderBy(v => v.Key));
    }

    [Fact]
    public async Task Respects_the_treadmills_own_limit_and_refuses_nonsense()
    {
        var (fake, client) = Real(FakeTreadmill.ValidCode);
        fake.Set("MaxIncline", 4);
        var treadmill = new InclineTreadmill(client, 3, Limits, Clocks.Real);
        await treadmill.ConnectAsync(default);
        Assert.Equal(4, await treadmill.SetInclineAsync(6));
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity }) await Assert.ThrowsAsync<ArgumentException>(() => treadmill.SetInclineAsync(bad));
        Assert.Equal(4.0, fake.Get("Incline"));
    }

    [Fact]
    public async Task Reading_never_unlocks_control()
    {
        var (fake, client) = Real(null);
        fake.Set("Kph", 3.21);
        fake.Set("Mode", 2);
        fake.Set("Distance", 54);
        fake.Set("CurrentIncline", 1);
        fake.Set("Calories", 1024);
        fake.Set("Unknown76", 19400);
        var before = State(fake);
        ITreadmill treadmill = new ReadOnlyTreadmill(client, 3, () => 7);
        await treadmill.ConnectAsync(default);
        Assert.Equal(new Sample(7, 3.21, 2, 54, 1, 1024, 1.94), await treadmill.ReadAsync());
        Assert.False(fake.Enabled);
        Assert.Equal(before.OrderBy(v => v.Key), State(fake).OrderBy(v => v.Key));
        Assert.False(treadmill is IInclineTreadmill);
        await treadmill.DisconnectAsync();
        Assert.False(fake.IsConnected);
    }

    [Fact]
    public void The_wrappers_offer_nothing_but_reading_and_the_incline()
    {
        var offered = typeof(InclineTreadmill).GetMethods().Where(m => m.DeclaringType != typeof(object)).Select(m => m.Name).Distinct().Order();
        Assert.Equal(["ConnectAsync", "DisconnectAsync", "ReadAsync", "SetInclineAsync"], offered);
    }

    [Fact]
    public async Task Stopping_puts_the_incline_back_before_disconnecting()
    {
        var treadmill = new Tilting();
        var source = Running(treadmill);
        source.RequestIncline(1.5);
        await Writes(treadmill, 1.5);
        await source.StopAsync();
        Assert.Equal([1.5, 0], treadmill.Writes);
        Assert.True(treadmill.Closed);
    }

    [Theory]
    [InlineData(2, true, new[] { 1.5, 0, 0, 0 })]
    [InlineData(99, false, new[] { 1.5, 0, 0, 0 })]
    public async Task Tries_again_to_put_it_back_when_stopping_and_says_if_it_failed(int failures, bool lowered, double[] writes)
    {
        var treadmill = new Tilting();
        var source = Running(treadmill);
        source.RequestIncline(1.5);
        await Writes(treadmill, 1.5);
        await Wait.UntilAsync(() => !source.HasRequest);
        treadmill.FailNext = failures;
        Assert.Equal(lowered, await source.StopAsync());
        Assert.Equal(writes, treadmill.Writes);
    }

    [Fact]
    public async Task A_refused_code_leaves_the_treadmill_readable()
    {
        var (wrong, readable) = (0, 0);
        InclineTreadmill Wrong()
        {
            wrong++;
            return new InclineTreadmill(Real("00ff").Item2, 3, Limits, Clocks.Real);
        }
        var samples = 0;
        var source = new TreadmillSource(Wrong, _ => samples++, Clocks.Real, 0, () => { readable++; return new Plain(); }) { ReconnectDelayS = 0 };
        source.Start();
        await Wait.UntilAsync(() => samples > 2);
        Assert.True(source.CodeRefused);
        Assert.Equal((2, 1), (wrong, readable));
        Assert.True(await source.StopAsync());
    }

    [Fact]
    public async Task Leaves_the_incline_alone_if_it_never_changed_it()
    {
        var treadmill = new Tilting { Now = 3 };
        var source = Running(treadmill);
        source.ResetIncline();
        await Wait.UntilAsync(() => !source.HasRequest);
        await source.StopAsync();
        Assert.Empty(treadmill.Writes);
    }

    [Fact]
    public async Task Never_raises_while_the_belt_is_stopped_and_forgets_the_request()
    {
        var treadmill = new Tilting { Mode = Sample.Paused };
        var source = Running(treadmill);
        source.RequestIncline(4);
        await Wait.UntilAsync(() => !source.HasRequest);
        treadmill.Mode = Sample.Active; // the belt starts again
        await Task.Delay(100);
        await source.StopAsync();
        Assert.Empty(treadmill.Writes);
    }

    [Fact]
    public async Task Forgets_a_request_held_up_by_a_lost_connection()
    {
        double now = 0;
        var treadmill = new Tilting();
        var source = new TreadmillSource(() => treadmill, _ => { }, () => now) { InclineGapS = 0 };
        source.RequestIncline(4);
        now = 11;
        source.Start();
        await Wait.UntilAsync(() => !source.HasRequest);
        await source.StopAsync();
        Assert.Empty(treadmill.Writes);
    }

    [Fact]
    public async Task A_read_only_treadmill_ignores_requests()
    {
        var treadmill = new Plain();
        var source = Running(treadmill);
        source.RequestIncline(4);
        await Task.Delay(100);
        await source.StopAsync();
        Assert.Empty(treadmill.Writes);
    }

    [Fact]
    public async Task Writes_are_spaced_out_even_when_they_fail_and_it_is_put_back()
    {
        double now = 100;
        var treadmill = new Tilting { Fail = true };
        var source = Running(treadmill, gap: 10, clock: () => Volatile.Read(ref now));
        for (int i = 0; i < 25; i++, now++)
        {
            source.RequestIncline(4);
            await Task.Delay(30);
        }
        Assert.Equal(3, treadmill.Writes.Count);
        await source.StopAsync();
        Assert.Equal(0, treadmill.Writes.Last()); // it may have moved, so put it back
    }

    [Fact]
    public async Task Raises_a_little_at_a_time_but_lowers_at_once()
    {
        var treadmill = new Tilting();
        var source = Running(treadmill);
        source.RequestIncline(5);
        await Writes(treadmill, 2);
        source.RequestIncline(5);
        await Writes(treadmill, 2, 4);
        source.RequestIncline(5);
        await Writes(treadmill, 2, 4, 5);
        source.RequestIncline(1);
        await Writes(treadmill, 2, 4, 5, 1);
        await source.StopAsync();
    }

    [Theory]
    [InlineData(1.0, new[] { 2, 1.0 })]
    [InlineData(3.0, new[] { 2.0 })] // never raises
    public async Task A_reset_goes_down_to_the_set_incline_even_with_the_belt_stopped(double resetPct, double[] writes)
    {
        var treadmill = new Tilting();
        var source = Running(treadmill, resetPct: resetPct);
        source.RequestIncline(2);
        await Writes(treadmill, 2);
        treadmill.Mode = Sample.Paused;
        source.ResetIncline();
        await Wait.UntilAsync(() => !source.HasRequest);
        await source.StopAsync();
        Assert.Equal(writes, treadmill.Writes);
    }
}

public class SourceTests
{
    /// Follows a script: a number is a speed, "error" fails, "refuse" does not connect. Ends with reads that hang for a moment.
    sealed class Scripted(params object[] script) : ITreadmill
    {
        readonly Queue<object> steps = new(script);
        public bool Closed;
        public Task ConnectAsync(CancellationToken stop) => steps.Count > 0 && steps.Peek() is "refuse" ? throw new IOException("no device") : Task.CompletedTask;
        public async Task<Sample> ReadAsync()
        {
            if (steps.Count == 0) { await Task.Delay(300); throw new TimeoutException(); }
            return steps.Dequeue() is int kph ? new Sample(0, kph, 2) : throw new IOException("read failed");
        }
        public Task DisconnectAsync() { Closed = true; return Task.CompletedTask; }
    }

    [Fact]
    public async Task Retries_reconnects_and_always_disconnects()
    {
        Scripted[] treadmills = [new("refuse"), new(1, "error", 2, "error", "error", 99), new(3)];
        var next = new Queue<Scripted>(treadmills);
        var got = new ConcurrentQueue<double>();
        var source = new TreadmillSource(() => next.Dequeue(), s => got.Enqueue(s.Kph), Clocks.Real) { ReconnectDelayS = 0 };
        source.Start();
        await Wait.UntilAsync(() => got.Count == 3);
        await source.StopAsync(); // while a read hangs
        Assert.Equal([1, 2, 3], got);
        Assert.All(treadmills, t => Assert.True(t.Closed));
    }
}
