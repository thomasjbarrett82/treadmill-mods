using System;
using System.Diagnostics;
using System.Globalization;

namespace RedDeadRun2.Core;

public enum InclineMode { Off, Practice, On }

/// Tells the bridge about the walk: the bridge measures it, records it and tilts the treadmill. After a lost connection
/// everything is said again, and the bridge carries on with the same walk. Never waits for the bridge.
public sealed class BridgeSession
{
    const int MoveMs = 100;
    const string DiscardMessage = "{\"cmd\":\"discard_activity\"}";

    readonly Func<string, bool> send;
    readonly Func<int> connection;
    readonly Stopwatch sinceMove = Stopwatch.StartNew();
    string begin = "", incline = "", inclineSent = "";
    bool discardUnsent;
    int told; // the connection that has heard all this

    /// send: one message, false if it could not be sent. connection: a number that changes with each new connection, 0 = none.
    public BridgeSession(Func<string, bool> send, Func<int> connection) => (this.send, this.connection) = (send, connection);

    public void Begin(bool record, double lat, double lon)
    {
        begin = FormattableString.Invariant($"{{\"cmd\":\"begin_session\",\"id\":\"{Guid.NewGuid():N}\",\"record\":{(record ? "true" : "false")},\"origin_lat\":{Number(lat)},\"origin_long\":{Number(lon)}}}");
        if (told != 0) told = -1; // say it at the next Update
    }

    /// Call on every tick.
    public void Update(InclineMode mode, double strength, double min, double max)
    {
        incline = $"{{\"cmd\":\"incline\",\"mode\":\"{mode.ToString().ToLowerInvariant()}\",\"strength\":{Number(strength)},\"min_pct\":{Number(min)},\"max_pct\":{Number(max)}}}";
        int now = connection();
        if (now == 0) { told = 0; return; }
        if (now != told)
        {
            if (discardUnsent && !send(DiscardMessage)) return;
            discardUnsent = false;
            if (!send(incline) || (begin != "" && !send(begin))) return; // tried again on the next tick
            (told, inclineSent) = (now, incline);
        }
        else if (incline != inclineSent && send(incline)) inclineSent = incline;
    }

    /// Whether it is time for Move. Finding the slope takes effort, so ask first.
    public bool WantsMove => begin != "" && told > 0 && sinceMove.ElapsedMilliseconds >= MoveMs;

    /// slopePct: of the ground ahead, or null if unknown or not walking.
    public void Move(double x, double y, double z, double? slopePct)
    {
        sinceMove.Restart();
        send($"{{\"cmd\":\"move\",\"x\":{Number(x)},\"y\":{Number(y)},\"z\":{Number(z)},\"slope_pct\":{(slopePct is { } s ? Number(s) : "null")}}}");
    }

    public void EndLap() => send("{\"cmd\":\"end_lap\"}");

    public void Discard()
    {
        begin = begin.Replace("\"record\":true", "\"record\":false"); // also makes the bridge discard it if this message gets lost
        discardUnsent = !send(DiscardMessage);
    }

    /// The bridge saves the activity and puts the treadmill back.
    public void End()
    {
        if (begin == "") return;
        begin = "";
        send("{\"cmd\":\"end_session\"}"); // if this gets lost, so has the connection, and the bridge ends it by itself
    }

    static string Number(double value) => Math.Round(value, 5).ToString("0.#####", CultureInfo.InvariantCulture);
}
