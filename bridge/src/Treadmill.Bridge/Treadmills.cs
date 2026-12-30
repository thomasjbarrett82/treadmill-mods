using IFit.Client;

namespace Treadmill.Bridge;

/// A treadmill that can only be read.
interface ITreadmill
{
    Task ConnectAsync(CancellationToken stop);
    Task<Sample> ReadAsync();
    Task DisconnectAsync();
}

/// Adds the one thing the bridge may ever write.
interface IInclineTreadmill : ITreadmill
{
    /// Returns what was sent, which may be less than asked for.
    Task<double> SetInclineAsync(double pct);
}

/// The only code that touches the iFit client. The client can also set the speed and start the belt.
/// This exposes reads only, and connects without the activation code that unlocks control.
class ReadOnlyTreadmill : ITreadmill
{
    /// The climb so far in tenths of a millimetre, going by our treadmill. Unknown75 read the same.
    const string Climb = "Unknown76";
    const double ClimbUnitsPerMetre = 10000;
    static readonly string[] Reads = ["Kph", "Distance", "CurrentIncline", "Mode", "Calories", Climb];

    readonly TimeSpan timeout;
    readonly Clock clock;
    private protected readonly IFitBleClient Client;

    public ReadOnlyTreadmill(string address, double readTimeoutS, Clock clock) : this(NewClient(address, null, readTimeoutS), readTimeoutS, clock) { }

    internal ReadOnlyTreadmill(IFitBleClient client, double readTimeoutS, Clock clock) =>
        (Client, timeout, this.clock) = (client, TimeSpan.FromSeconds(readTimeoutS), clock);

    private protected static IFitBleClient NewClient(string address, string? code, double readTimeoutS) =>
        new(address, code, new IFitClientOptions { ResponseTimeout = TimeSpan.FromSeconds(readTimeoutS) });

    public async Task ConnectAsync(CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        try { await Client.ConnectAsync(limit.Token); }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { throw new TimeoutException("could not connect within 45 s"); }
    }

    public async Task<Sample> ReadAsync()
    {
        var values = await Bounded(Client.ReadAsync(Reads));
        return new Sample(clock(), Convert.ToDouble(values["Kph"]), Convert.ToInt32(values["Mode"]),
            values.TryGetValue("Distance", out var metres) ? Convert.ToInt64(metres) : null,
            values.TryGetValue("CurrentIncline", out var pct) ? Convert.ToDouble(pct) : null,
            values.TryGetValue("Calories", out var kcal) ? Convert.ToDouble(kcal) : null,
            values.TryGetValue(Climb, out var climb) ? Convert.ToDouble(climb) / ClimbUnitsPerMetre : null);
    }

    /// The client limits the wait for a reply, but not for Windows to send the request.
    private protected Task<T> Bounded<T>(Task<T> task) => task.WaitAsync(timeout + TimeSpan.FromSeconds(1));
    private protected Task Bounded(Task task) => task.WaitAsync(timeout + TimeSpan.FromSeconds(1));

    public async Task DisconnectAsync()
    {
        try { await Client.DisconnectAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (Exception e) { Log.Warn($"Disconnect: {e.Message}"); }
        finally { Client.Dispose(); } // closes the connection even if the line above failed
    }
}

/// Also sets the incline, within fixed limits.
sealed class InclineTreadmill : ReadOnlyTreadmill, IInclineTreadmill
{
    readonly InclineConfig limits;

    public InclineTreadmill(string address, double readTimeoutS, InclineConfig limits, Clock clock)
        : this(NewClient(address, limits.ActivationCode, readTimeoutS), readTimeoutS, limits, clock) { }

    internal InclineTreadmill(IFitBleClient client, double readTimeoutS, InclineConfig limits, Clock clock)
        : base(client, readTimeoutS, clock) => this.limits = limits;

    public async Task<double> SetInclineAsync(double pct)
    {
        var device = Client.EquipmentInformation?.Values;
        double low = Math.Max(limits.MinPct, Limit("MinIncline", limits.MinPct)), high = Math.Min(limits.MaxPct, Limit("MaxIncline", limits.MaxPct));
        if (!double.IsFinite(pct) || low > high) throw new ArgumentException($"cannot set incline {pct}");
        pct = Math.Clamp(pct, low, high);
        await Bounded(Client.SetInclineAsync(pct));
        return pct;

        double Limit(string name, double other) => device != null && device.TryGetValue(name, out var value) ? Convert.ToDouble(value) : other;
    }
}
