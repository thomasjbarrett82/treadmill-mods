using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Treadmill.Bridge;

/// Sends readings to the game mods as JSON lines on 127.0.0.1. See protocol/README.md.
///
/// With a source for the incline it also accepts {"cmd":"set_incline","pct":N}, where null means "put it
/// back". Anything else gets the sender disconnected, so that a web page cannot slip a command in.
/// Without one it never reads from the games at all.
sealed class GameServer : IDisposable
{
    const double SendS = 0.1, GameGoneS = 10;
    const int MaxLine = 4096;

    sealed record Message(
        [property: JsonPropertyName("t")] long T,
        [property: JsonPropertyName("speed_mps")] double SpeedMps,
        [property: JsonPropertyName("distance_m")] long? DistanceM,
        [property: JsonPropertyName("incline_pct")] double? InclinePct,
        [property: JsonPropertyName("source")] string Source,
        [property: JsonPropertyName("belt_moving")] bool BeltMoving,
        [property: JsonPropertyName("stale")] bool Stale,
        [property: JsonPropertyName("can_incline")] bool CanIncline);

    sealed class Client(Socket socket)
    {
        public readonly Socket Socket = socket;
        public byte[] Unfinished = [];
    }

    readonly SpeedTracker tracker;
    readonly Clock clock;
    readonly ISource? inclineSource;
    readonly InclineConfig incline;
    readonly Socket server = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    readonly List<Client> clients = [];
    Client? requester; // whoever last asked for an incline
    double? goneAt; // when they disconnected
    double nextSend;
    bool closed;

    public GameServer(int port, SpeedTracker tracker, Clock clock, ISource? inclineSource = null, InclineConfig? incline = null)
    {
        (this.tracker, this.clock, this.inclineSource, this.incline) = (tracker, clock, inclineSource, incline ?? new());
        server.ExclusiveAddressUse = true; // Windows would otherwise let two bridges share the port
        try
        {
            server.Bind(new IPEndPoint(IPAddress.Loopback, port));
            server.Listen();
        }
        catch (SocketException e)
        {
            server.Dispose();
            throw new ConfigException($"port {port} is in use; is another bridge running? ({e.Message})");
        }
        server.Blocking = false;
    }

    public int Port => ((IPEndPoint)server.LocalEndPoint!).Port;
    public int Clients => clients.Count;

    /// Call often, always from the same thread.
    public void Update(double speed)
    {
        while (server.Poll(0, SelectMode.SelectRead))
        {
            var socket = server.Accept();
            (socket.Blocking, socket.NoDelay) = (false, true);
            clients.Add(new Client(socket));
        }
        double now = clock();
        if (inclineSource != null) ReadRequests(inclineSource, now);
        if (now < nextSend) return;
        nextSend = now + SendS;
        Send(speed, tracker.IsStale(now));
    }

    void Send(double speed, bool stale)
    {
        var sample = tracker.Sample;
        byte[] line = [.. JsonSerializer.SerializeToUtf8Bytes(new Message(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Math.Round(speed, 3),
            sample?.DistanceM, sample?.InclinePct, "ifit", speed > 0, stale, inclineSource != null)), (byte)'\n'];
        foreach (var client in clients.ToList())
        {
            int sent = client.Socket.Send(line, SocketFlags.None, out var error);
            if (error != SocketError.Success || sent != line.Length) Drop(client); // gone, or not reading
        }
    }

    void Drop(Client client)
    {
        client.Socket.Dispose();
        clients.Remove(client);
        if (client == requester) (requester, goneAt) = (null, clock());
    }

    void ReadRequests(ISource source, double now)
    {
        var buffer = new byte[MaxLine];
        foreach (var client in clients.ToList())
        {
            int count = client.Socket.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) continue;
            byte[] data = [.. client.Unfinished, .. buffer.AsSpan(0, count)];
            bool good = error == SocketError.Success && count > 0;
            for (int end; good && (end = Array.IndexOf(data, (byte)'\n')) >= 0; data = data[(end + 1)..]) good = Handle(source, client, data.AsMemory(0, end));
            client.Unfinished = data;
            if (!good || data.Length > MaxLine) Drop(client);
        }
        if (goneAt is { } gone && now - gone > GameGoneS)
        {
            goneAt = null;
            source.ResetIncline();
        }
    }

    bool Handle(ISource source, Client client, ReadOnlyMemory<byte> line)
    {
        double? pct;
        try
        {
            using var json = JsonDocument.Parse(line);
            var message = json.RootElement;
            if (message.GetProperty("cmd").GetString() != "set_incline") throw new FormatException("not an incline request");
            var value = message.GetProperty("pct");
            pct = value.ValueKind == JsonValueKind.Null ? null : value.GetDouble();
            if (pct is { } number && !double.IsFinite(number)) throw new FormatException("not a number");
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            Log.Warn($"Disconnected a program that sent something unexpected: {e.Message}");
            return false;
        }
        (requester, goneAt) = (client, null);
        if (pct is { } wanted) source.RequestIncline(Math.Clamp(wanted, incline.MinPct, incline.MaxPct));
        else source.ResetIncline();
        return true;
    }

    /// Tells the games that there is no more signal.
    public void Dispose()
    {
        if (closed) return;
        closed = true;
        Send(0, stale: true);
        foreach (var client in clients)
        {
            // Closing with unread requests in the buffer would discard that last line.
            try { client.Socket.Shutdown(SocketShutdown.Send); } catch (SocketException) { }
            client.Socket.Dispose();
        }
        clients.Clear();
        server.Dispose();
    }
}
