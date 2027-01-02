using IFit;

namespace Treadmill.Bridge;

/// Where readings come from.
interface ISource
{
    string Status { get; }
    void Start();
    /// Puts the incline back, disconnects cleanly and waits for it. False if the treadmill may still be raised.
    Task<bool> StopAsync();
    /// The treadmill does not accept the activation code, so it can only be read.
    bool CodeRefused { get; }
    void RequestIncline(double pct);
    /// Go back to the reset incline, if we ever changed it.
    void ResetIncline();
}

/// Polls the treadmill, reconnecting until stopped. Incline requests are carried out between reads.
/// They only ever raise the treadmill while the belt is moving, a little at a time, and are forgotten
/// if they cannot be carried out soon.
sealed class TreadmillSource(Func<ITreadmill> make, Action<Sample> onSample, Clock clock, double resetPct = 0, Func<ITreadmill>? makeReadOnly = null) : ISource
{
    const int MaxFailedReads = 2, MaxRefusals = 2, LastResets = 3;
    const double RequestLifeS = 10, MaxRaisePct = 2;

    public double ReconnectDelayS { get; init; } = 5; // Windows needs a gap between Bluetooth connections
    public double InclineGapS { get; init; } = InclineFollower.MinIntervalSeconds;
    public double ResetGapS { get; init; } = 2;

    /// Pct null = reset.
    sealed record Request(double? Pct, double AskedAt);

    readonly CancellationTokenSource stop = new();
    Task? running;
    Request? wanted; // written by the output loop, taken by our task
    double? leftAt; // the highest incline our writes may have left behind; null if there is nothing to put back
    double writtenAt = double.NegativeInfinity;
    volatile string status = "starting";
    volatile bool codeRefused;
    bool codeAccepted;
    int refusals;

    public string Status => status;
    public bool CodeRefused => codeRefused;
    internal bool HasRequest => Volatile.Read(ref wanted) != null;

    public void RequestIncline(double pct) => Volatile.Write(ref wanted, new Request(pct, clock()));
    public void ResetIncline() => Volatile.Write(ref wanted, new Request(null, clock()));

    public void Start() => running = Task.Run(RunAsync);

    public async Task<bool> StopAsync()
    {
        stop.Cancel();
        if (running != null)
            try { await running.WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (TimeoutException) { Log.Warn("The treadmill did not disconnect cleanly; wait 30 s before reconnecting."); }
        return leftAt == null;
    }

    async Task RunAsync()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var treadmill = codeRefused && makeReadOnly != null ? makeReadOnly() : make();
                try
                {
                    status = "connecting";
                    await treadmill.ConnectAsync(stop.Token);
                    status = "connected";
                    if (treadmill is IInclineTreadmill) codeAccepted = true;
                    await PollAsync(treadmill);
                    if (treadmill is IInclineTreadmill tilting) await LastResetAsync(tilting);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
                catch (ActivationException e) when (!codeAccepted)
                {
                    Log.Warn($"Treadmill: {e.Message}");
                    // Twice, because it also looks like this when a reply gets lost.
                    if (++refusals >= MaxRefusals && makeReadOnly != null) codeRefused = true;
                }
                catch (Exception e) { Log.Warn($"Treadmill: {e.GetType().Name}: {e.Message}"); }
                finally { await treadmill.DisconnectAsync(); }
                status = "reconnecting";
                await Task.Delay(TimeSpan.FromSeconds(ReconnectDelayS), stop.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            status = "crashed";
            Log.Warn($"The treadmill task crashed: {e}");
        }
    }

    /// Reads back to back until stopped; the client's own delays set the rate (about 2.4 a second). A read in
    /// progress is not cut short: its late reply could be taken for the answer to the next request.
    async Task PollAsync(ITreadmill treadmill)
    {
        int failures = 0;
        while (!stop.IsCancellationRequested)
        {
            Sample sample;
            try { sample = await treadmill.ReadAsync(); }
            catch (Exception) when (stop.IsCancellationRequested) { return; }
            catch (Exception) when (++failures < MaxFailedReads)
            {
                await Task.Delay(200);
                continue;
            }
            failures = 0;
            onSample(sample);
            if (treadmill is IInclineTreadmill tilting && !stop.IsCancellationRequested) await AdjustInclineAsync(tilting, sample);
        }
    }

    async Task AdjustInclineAsync(IInclineTreadmill treadmill, Sample sample)
    {
        if (Volatile.Read(ref wanted) is not { } request) return;
        double now = clock();
        if (request.Pct is not { } pct)
        {
            if (now - writtenAt >= ResetGapS && await ResetAsync(treadmill, sample)) DoneWith(request);
            return;
        }
        if (sample.BeltMps == 0 || sample.InclinePct is not { } current || now - request.AskedAt > RequestLifeS)
        {
            DoneWith(request);
            return;
        }
        if (now - writtenAt < InclineGapS) return;
        await WriteAsync(treadmill, Math.Min(pct, current + MaxRaisePct));
        DoneWith(request); // the game asks again if it is still needed
    }

    /// Unless there is a newer one by now.
    void DoneWith(Request request) => Interlocked.CompareExchange(ref wanted, null, request);

    /// Puts the incline back if we changed it. Never raises it. Returns true when settled.
    async Task<bool> ResetAsync(IInclineTreadmill treadmill, Sample? sample)
    {
        if (leftAt is not { } left) return true;
        if (Math.Max(left, sample?.InclinePct ?? 0) > resetPct && !await WriteAsync(treadmill, resetPct)) return false;
        leftAt = null;
        return true;
    }

    /// On the way out, when there is no later chance.
    async Task LastResetAsync(IInclineTreadmill treadmill)
    {
        for (int i = 1; !await ResetAsync(treadmill, null) && i < LastResets; i++) await Task.Delay(500);
    }

    async Task<bool> WriteAsync(IInclineTreadmill treadmill, double pct)
    {
        writtenAt = clock();
        leftAt = Math.Max(pct, leftAt ?? 0); // it may have moved even if the reply gets lost
        try
        {
            leftAt = await treadmill.SetInclineAsync(pct);
            return true;
        }
        catch (Exception e)
        {
            Log.Warn($"Incline {pct} not confirmed: {e.GetType().Name}: {e.Message}");
            return false;
        }
    }
}

/// Pretend treadmill: ramps from 0 to 9 mph and back, pauses, walks, loses contact, and repeats.
sealed class SimSource(Action<Sample> onSample, Clock clock) : ISource
{
    const double KcalPerMetre = 0.07; // roughly right for 70 kg
    const double PeakKph = 14.5, RampS = 30, PauseS = 4, WalkS = 5, LostS = 5;

    readonly CancellationTokenSource stop = new();
    Task? running;
    double incline;

    public string Status { get; private set; } = "simulated";
    public void RequestIncline(double pct) => Volatile.Write(ref incline, pct);
    public void ResetIncline() => Volatile.Write(ref incline, 0);
    public void Start() => running = Task.Run(RunAsync);
    public bool CodeRefused => false;

    public async Task<bool> StopAsync()
    {
        stop.Cancel();
        if (running != null) await running;
        return true;
    }

    /// Speed and mode at a time, or null while contact is lost.
    internal static (double Kph, int Mode)? At(double t)
    {
        t %= 2 * RampS + PauseS + WalkS + LostS;
        if (t < 2 * RampS) return (PeakKph * (1 - Math.Abs(t - RampS) / RampS), Sample.Active);
        t -= 2 * RampS;
        return t < PauseS ? (0, Sample.Paused) : t < PauseS + WalkS ? (3.6, Sample.Active) : null;
    }

    async Task RunAsync()
    {
        double start = clock(), last = start, metres = 0, climb = 0;
        try
        {
            while (true)
            {
                await Task.Delay(420, stop.Token);
                double now = clock();
                var state = At(now - start);
                Status = state == null ? "simulated: contact lost" : "simulated";
                if (state is var (kph, mode))
                {
                    var sample = new Sample(now, kph, mode);
                    double walked = sample.BeltMps * (now - last), pct = Volatile.Read(ref incline);
                    metres += walked;
                    climb += walked * pct / 100;
                    onSample(sample with { DistanceM = (long)metres, InclinePct = pct, Kcal = metres * KcalPerMetre, ClimbM = climb });
                }
                last = now;
            }
        }
        catch (OperationCanceledException) { }
    }
}
