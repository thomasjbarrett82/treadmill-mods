using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace GTRunV.Core;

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
    volatile Reading? latest;
    volatile bool connected;

    public BridgeClient(int port)
    {
        this.port = port;
        new Thread(Run) { IsBackground = true, Name = "GTRunV bridge" }.Start();
    }

    /// The latest reading, or null if there is no trustworthy recent one.
    public Telemetry? Current =>
        latest is { } r && connected && !r.Data.Stale && r.Age.ElapsedMilliseconds < StaleMs ? r.Data : null;

    public bool Connected => connected;

    void Run()
    {
        while (!stop.IsSet)
        {
            try
            {
                using var client = new TcpClient { ReceiveTimeout = StaleMs };
                lock (gate)
                {
                    if (stop.IsSet) return;
                    socket = client;
                }
                client.Connect("127.0.0.1", port);
                using var reader = new StreamReader(client.GetStream());
                connected = true;
                while (reader.ReadLine() is { } line)
                    if (Telemetry.Parse(line) is { } data)
                        latest = new Reading(data);
            }
            catch (Exception)
            {
                // Bridge not running, gone or silent: try again below. Catches everything, because an
                // exception that escapes a background thread takes the whole game down.
            }
            connected = false;
            latest = null; // or the old speed would come back on reconnecting
            stop.Wait(RetryMs);
        }
    }

    public void Dispose()
    {
        stop.Set();
        lock (gate) socket?.Close(); // unblocks a waiting read
    }
}
