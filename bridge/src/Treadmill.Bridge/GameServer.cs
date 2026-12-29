using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Treadmill.Bridge;

/// Sends readings to the game mods as JSON lines on 127.0.0.1. See protocol/README.md.
///
/// Passes what the games send on to the session. Whoever sends anything unexpected is disconnected, so that a web page
/// cannot slip a command in.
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
        [property: JsonPropertyName("can_incline")] bool CanIncline,
        [property: JsonPropertyName("status")] string Status,
        [property: JsonPropertyName("session_m")] double? SessionM,
        [property: JsonPropertyName("session_s")] double? SessionS,
        [property: JsonPropertyName("recording")] bool Recording,
        [property: JsonPropertyName("slope_pct")] double SlopePct,
        [property: JsonPropertyName("practice_pct")] double? PracticePct,
        [property: JsonPropertyName("notice")] string Notice);

    sealed class Client(Socket socket)
    {
        public readonly Socket Socket = socket;
        public byte[] Unfinished = [];
    }

    readonly SpeedTracker tracker;
    readonly Clock clock;
    readonly GameSession session;
    readonly Func<string> status;
    readonly Socket server = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    readonly List<Client> clients = [];
    Client? player; // whoever last told us something
    double? goneAt; // when they disconnected
    double nextSend;
    bool closed;

    public GameServer(int port, SpeedTracker tracker, Clock clock, GameSession session, Func<string>? status = null)
    {
        (this.tracker, this.clock, this.session, this.status) = (tracker, clock, session, status ?? (() => ""));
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
        ReadMessages(now);
        session.Update(speed);
        if (now < nextSend) return;
        nextSend = now + SendS;
        Send(speed, tracker.IsStale(now));
    }

    void Send(double speed, bool stale)
    {
        var sample = tracker.Sample;
        byte[] line = [.. JsonSerializer.SerializeToUtf8Bytes(new Message(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Math.Round(speed, 3),
            sample?.DistanceM, sample?.InclinePct, "ifit", speed > 0, stale, session.CanIncline, status(),
            Round(session.Metres), Round(session.MovingS), session.Recording, Math.Round(session.SlopePct, 2), session.PracticePct, session.Notice)), (byte)'\n'];
        foreach (var client in clients.ToList())
        {
            int sent = client.Socket.Send(line, SocketFlags.None, out var error);
            if (error != SocketError.Success || sent != line.Length) Drop(client); // gone, or not reading
        }
    }

    static double? Round(double? value) => value is { } v ? Math.Round(v, 1) : null;

    void Drop(Client client)
    {
        client.Socket.Dispose();
        clients.Remove(client);
        if (client == player) (player, goneAt) = (null, clock());
    }

    void ReadMessages(double now)
    {
        var buffer = new byte[MaxLine];
        foreach (var client in clients.ToList())
        {
            int count = client.Socket.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) continue;
            byte[] data = [.. client.Unfinished, .. buffer.AsSpan(0, count)];
            bool good = error == SocketError.Success && count > 0;
            for (int end; good && (end = Array.IndexOf(data, (byte)'\n')) >= 0; data = data[(end + 1)..]) good = Handle(client, data.AsMemory(0, end));
            client.Unfinished = data;
            if (!good || data.Length > MaxLine) Drop(client);
        }
        if (goneAt is { } gone && now - gone > GameGoneS)
        {
            goneAt = null;
            session.SetIncline(new InclineWish(InclineMode.Off));
            session.End();
        }
    }

    bool Handle(Client client, ReadOnlyMemory<byte> line)
    {
        try { GameMessage.Handle(line, session); }
        catch (FormatException e)
        {
            Log.Warn($"Disconnected a program that sent something unexpected: {e.Message}");
            return false;
        }
        (player, goneAt) = (client, null);
        return true;
    }

    /// Ends the session, and tells the games that there is no more signal.
    public void Dispose()
    {
        if (closed) return;
        closed = true;
        session.End();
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
