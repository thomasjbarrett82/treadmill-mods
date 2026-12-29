using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Bluetooth;
using IFit.Client;
using IFit.Protocol;

namespace IFit.Tests
{
    /// <summary>A treadmill that speaks the iFit protocol, on the other side of a fake BLE connection.</summary>
    internal sealed class FakeTreadmill : IBleConnection
    {
        public const string ValidCode = "0102030405060708";

        private readonly ResponseAssembler _requests = new ResponseAssembler();
        private Action<byte[]>? _notify;

        public ConcurrentDictionary<int, byte[]> Values { get; } = new ConcurrentDictionary<int, byte[]>();
        public HashSet<int> UnknownIds { get; } = new HashSet<int>();
        public byte EquipmentType { get; set; } = 4;
        public bool IgnoreRequests { get; set; }
        public bool CorruptChecksum { get; set; }
        public bool HasIFitService { get; set; } = true;
        public bool Enabled { get; private set; }

        /// <summary>Decides from the current and the requested mode whether to refuse a change.</summary>
        public Func<Mode, Mode, bool> RefuseMode { get; set; } = (_, _) => false;

        public string Address => "AA:BB:CC:DD:EE:FF";
        public bool IsConnected { get; private set; }

        public IReadOnlyList<BleService> Services => new[]
        {
            new BleService(IFitProtocol.ServiceUuid, HasIFitService
                ? new[]
                {
                    new BleCharacteristic(IFitProtocol.RxUuid, 1, GattProperties.Notify),
                    new BleCharacteristic(IFitProtocol.TxUuid, 2, GattProperties.WriteWithoutResponse),
                }
                : new BleCharacteristic[0]),
        };

        public FakeTreadmill()
        {
            foreach (var name in new[] { "Kph", "Incline", "Distance", "Pulse", "Mode", "CurrentKph", "CurrentIncline", "Metric", "MaxPulse" })
                Set(name, name == "Pulse" ? new PulseReading(0) : (object)0);
            Set("MaxKph", 19.3);
            Set("MinKph", 0.8);
            Set("MaxIncline", 15);
            Set("MinIncline", 0);
            Set("Mode", Mode.Idle);
        }

        public static IFitClientOptions FastOptions => new IFitClientOptions
        {
            ResponseTimeout = TimeSpan.FromMilliseconds(300),
            WriteDelay = TimeSpan.Zero,
            SettleDelay = TimeSpan.Zero,
        };

        public void Set(string name, object value)
        {
            var characteristic = Characteristics.ByName[name];
            var data = new byte[characteristic.Converter!.Size];
            characteristic.Converter.Encode(data, 0, value);
            Values[characteristic.Id] = data;
        }

        public object Get(string name)
        {
            var characteristic = Characteristics.ByName[name];
            return characteristic.Converter!.Decode(Values[characteristic.Id], 0);
        }

        public Task ConnectAsync(CancellationToken cancellationToken)
        {
            IsConnected = true;
            return Task.CompletedTask;
        }

        public Task DisconnectAsync()
        {
            IsConnected = false;
            return Task.CompletedTask;
        }

        public void Dispose() => IsConnected = false;

        public Task<byte[]> ReadAsync(Guid characteristic, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task StartNotifyAsync(Guid characteristic, Action<byte[]> handler, CancellationToken cancellationToken)
        {
            Assert(characteristic == IFitProtocol.RxUuid);
            _notify = handler;
            return Task.CompletedTask;
        }

        public Task StopNotifyAsync(Guid characteristic) => Task.CompletedTask;

        public Task WriteWithoutResponseAsync(Guid characteristic, byte[] value, CancellationToken cancellationToken)
        {
            Assert(IsConnected && characteristic == IFitProtocol.TxUuid);
            var request = _requests.Add(value);
            if (request == null || IgnoreRequests)
                return Task.CompletedTask;

            var response = Respond(request);
            Task.Run(() =>
            {
                foreach (var message in MessageFraming.Split(response))
                    _notify!(message);
            });
            return Task.CompletedTask;
        }

        private byte[] Respond(byte[] request)
        {
            var command = (Command)request[6];
            var payload = request.Skip(7).Take(request.Length - 8).ToArray();
            var ids = Values.Keys.Concat(UnknownIds).ToList();
            switch (command)
            {
                case Command.EquipmentInformation:
                    return Response(command, 2, new byte[8].Concat(IFitProtocol.BuildBitmap(ids)));
                case Command.SupportedCapabilities:
                    return Response(command, 2, new byte[] { 2, 65, 66 });
                case Command.SupportedCommands:
                    return Response(command, 2, new byte[] { 3, 0x82, 0x84, 0x95 });
                case Command.EquipmentReference:
                    return Response(command, 2, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0x2c, 0xfe, 0x05, 0x00 });
                case Command.EquipmentFirmware:
                    return Response(command, 2, new byte[] { 0, 0, 0 }.Concat("0.1.0908".Select(c => (byte)c)).Concat(new byte[] { 1, 42 }));
                case Command.EquipmentSerial:
                    return Response(command, 2, new byte[] { 6 }.Concat("AB1234".Select(c => (byte)c)));
                case Command.Enable:
                    Enabled = Hex.Encode(payload) == ValidCode;
                    return Response(command, Enabled ? (byte)2 : (byte)3, new byte[0]);
                case Command.WriteAndRead:
                    var position = 0;
                    var writes = ReadBitmap(payload, ref position);
                    if (writes.SequenceEqual(new[] { 12 }) && RefuseMode((Mode)Values[12][0], (Mode)payload[position]))
                        return Response(command, 4, new byte[0]);
                    foreach (var id in writes)
                    {
                        var size = Values[id].Length;
                        Values[id] = payload.Skip(position).Take(size).ToArray();
                        position += size;
                    }

                    var reads = ReadBitmap(payload, ref position);
                    Assert(position == payload.Length);
                    return Response(command, 2, reads.SelectMany(id => UnknownIds.Contains(id) ? new byte[] { 0xCA, 0xFE, 0x01 } : Values[id]));
                default:
                    return Response(command, 2, new byte[0]);
            }
        }

        private static List<int> ReadBitmap(byte[] payload, ref int position)
        {
            var length = payload[position++];
            var start = position;
            position += length;
            return Enumerable.Range(0, length * 8).Where(id => (payload[start + (id / 8)] & (1 << (id % 8))) != 0).ToList();
        }

        private byte[] Response(Command command, byte status, IEnumerable<byte> data)
        {
            var response = IFitProtocol.BuildRequest((SportsEquipment)EquipmentType, command, new[] { status }.Concat(data).ToArray());
            response[0] = 1;
            if (CorruptChecksum)
                response[response.Length - 1]++;
            return response;
        }

        private static void Assert(bool condition)
        {
            if (!condition)
                throw new InvalidOperationException("The treadmill received an invalid request");
        }
    }

    internal sealed class FakeGattServer : IGattServer
    {
        public Func<Guid, byte[], Task>? WriteHandler { get; set; }
        public IReadOnlyList<GattCharacteristicSpec> Characteristics { get; private set; } = new GattCharacteristicSpec[0];
        public ConcurrentQueue<(Guid Uuid, string Value)> Notifications { get; } = new ConcurrentQueue<(Guid, string)>();
        public bool IsRunning { get; private set; }

        public Task StartAsync(Guid service, IReadOnlyList<GattCharacteristicSpec> characteristics, CancellationToken cancellationToken)
        {
            Characteristics = characteristics;
            IsRunning = true;
            return Task.CompletedTask;
        }

        public Task StopAsync()
        {
            IsRunning = false;
            return Task.CompletedTask;
        }

        public Task NotifyAsync(Guid characteristic, byte[] value)
        {
            Notifications.Enqueue((characteristic, Hex.Encode(value)));
            return Task.CompletedTask;
        }

        public IReadOnlyList<string> Sent(Guid characteristic) =>
            Notifications.Where(n => n.Uuid == characteristic).Select(n => n.Value).ToList();
    }

    internal static class Wait
    {
        public static async Task UntilAsync(Func<bool> condition)
        {
            for (var i = 0; i < 500; i++)
            {
                if (condition())
                    return;
                await Task.Delay(10);
            }

            throw new TimeoutException("The condition was not met");
        }
    }
}
