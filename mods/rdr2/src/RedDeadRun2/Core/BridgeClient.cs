using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace RedDeadRun2.Core;

/// Reads the bridge on its own thread, reconnecting until disposed. Never touches the game.
public sealed class BridgeClient : IDisposable
{
    public const int StaleMs = 2000;
    const int RetryMs = 1000;

    sealed class Reading
    {
        public Reading(Telemetry data) => Data = data;
        public readonly Telemetry Data;
        public readonly Stopwatch Age = Stopwatch.StartNew();
    }

    readonly int port;
    readonly ManualResetEventSlim stop = new(false);
    readonly object gate = new();
    TcpClient? socket;
    NetworkStream? stream; // set only while connected; guarded by gate
    volatile Reading? latest;
    volatile bool connected;
    volatile int connection;
    readonly ConcurrentQueue<string> notices = new();
    string lastNotice = "";

    public BridgeClient(int port)
    {
        this.port = port;
        new Thread(Run) { IsBackground = true, Name = "RedDeadRun2 bridge" }.Start();
    }

    /// The latest reading, or null if there is no trustworthy recent one.
    public Telemetry? Current =>
        latest is { } r && connected && !r.Data.Stale && r.Age.ElapsedMilliseconds < StaleMs ? r.Data : null;

    public bool Connected => connected;

    /// Another number for each connection, or 0 while there is none.
    public int Connection => connected ? connection : 0;

    /// The latest line even if the treadmill is not answering, or null without a connection.
    public Telemetry? Latest => connected ? latest?.Data : null;

    /// The next thing the bridge wants to tell the player, once. Null if there is nothing.
    public string? TakeNotice() => notices.TryDequeue(out var text) ? text : null;

    /// What the bridge last said about the treadmill, or "".
    public string TreadmillStatus => connected ? latest?.Data.Status ?? "" : "";

    void Run()
    {
        while (!stop.IsSet)
        {
            try
            {
                using var client = new TcpClient { ReceiveTimeout = StaleMs, SendTimeout = 200, NoDelay = true };
                lock (gate)
                {
                    if (stop.IsSet) return;
                    socket = client;
                }
                client.Connect("127.0.0.1", port);
                using var reader = new StreamReader(client.GetStream());
                lock (gate) stream = client.GetStream();
                connection++;
                connected = true;
                while (reader.ReadLine() is { } line)
                    if (Telemetry.Parse(line) is { } data)
                    {
                        latest = new Reading(data);
                        string notice = data.Notice ?? "";
                        if (notice != "" && notice != lastNotice) notices.Enqueue(notice);
                        lastNotice = notice;
                    }
            }
            catch (Exception)
            {
                // Bridge not running, gone or silent: try again below. Catches everything, because an
                // exception that escapes a background thread takes the whole game down.
            }
            connected = false;
            lock (gate) stream = null;
            latest = null; // or the old speed would come back on reconnecting
            stop.Wait(RetryMs);
        }
    }

    /// Sends one message. False if it could not be sent.
    public bool Send(string message)
    {
        byte[] line = Encoding.UTF8.GetBytes(message + "\n");
        lock (gate)
        {
            if (stream == null) return false;
            try { stream.Write(line, 0, line.Length); return true; }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { return false; }
        }
    }

    public void Dispose()
    {
        stop.Set();
        lock (gate) socket?.Close(); // unblocks a waiting read
    }
}
