using IFit;
using IFit.Client;

namespace Treadmill.Bridge;

/// Finds the activation code that unlocks control of a treadmill, by trying the known ones. It writes nothing else to
/// the treadmill, and refuses while the belt is running.
static class CodeFinder
{
    const int Attempts = 3;

    /// first: a code to try before the known ones, or "".
    public static async Task<string> FindAsync(Func<IFitBleClient> make, string first, Action<string> say, CancellationToken stop, double reconnectDelayS = 5, IEnumerable<string>? known = null)
    {
        var codes = new[] { first }.Where(c => c != "").Concat(known ?? ActivationCode.LoadKnown().Select(c => c.Code)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        IFitBleClient? client = null;
        try
        {
            for (int i = 0; i < codes.Count; i++)
                for (int attempt = 1; attempt <= Attempts; attempt++)
                {
                    if (client is not { IsConnected: true })
                    {
                        await LetGoAsync(client);
                        say("Connecting to the treadmill");
                        client = await ConnectAsync(make, reconnectDelayS, stop);
                    }
                    say($"Trying activation code {i + 1} of {codes.Count}");
                    Log.Secret = codes[i];
                    try
                    {
                        await client.TryActivationCodesAsync([new ActivationCode(codes[i], "")], null, stop);
                        return codes[i];
                    }
                    catch (IFitException) when (!stop.IsCancellationRequested)
                    {
                        if (client.IsConnected) break; // it said no. Otherwise the connection was lost, so ask again.
                    }
                }
            throw new IFitException($"none of the {codes.Count} known activation codes works on this treadmill");
        }
        finally { await LetGoAsync(client); }
    }

    static async Task<IFitBleClient> ConnectAsync(Func<IFitBleClient> make, double delayS, CancellationToken stop)
    {
        for (int attempt = 1; ; attempt++)
        {
            var client = make();
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(TimeSpan.FromSeconds(45));
                await client.ConnectAsync(limit.Token);
                var values = await client.ReadAsync(["Mode"], limit.Token);
                if (Convert.ToInt32(values["Mode"]) is Sample.Active or Sample.Warmup) throw new ConfigException("stop the belt first, then try again");
                return client;
            }
            catch (Exception e)
            {
                await LetGoAsync(client);
                stop.ThrowIfCancellationRequested();
                if (e is ConfigException) throw;
                if (attempt == Attempts) throw new IFitException("could not connect to the treadmill: " + (e is OperationCanceledException ? "no answer" : e.Message));
            }
            await Task.Delay(TimeSpan.FromSeconds(delayS), stop); // Windows needs a gap between Bluetooth connections
        }
    }

    static async Task LetGoAsync(IFitBleClient? client)
    {
        if (client == null) return;
        try { await client.DisconnectAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (Exception e) { Log.Warn($"Disconnect: {e.Message}"); }
        finally { client.Dispose(); }
    }
}
