using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace IFit.Bluetooth
{
    /// <summary>GATT client connection to a BLE peripheral.</summary>
    public interface IBleConnection : IDisposable
    {
        string Address { get; }
        bool IsConnected { get; }

        /// <summary>Services discovered when connecting.</summary>
        IReadOnlyList<BleService> Services { get; }

        Task ConnectAsync(CancellationToken cancellationToken);
        Task DisconnectAsync();
        Task<byte[]> ReadAsync(Guid characteristic, CancellationToken cancellationToken);
        Task WriteWithoutResponseAsync(Guid characteristic, byte[] value, CancellationToken cancellationToken);
        Task StartNotifyAsync(Guid characteristic, Action<byte[]> handler, CancellationToken cancellationToken);
        Task StopNotifyAsync(Guid characteristic);
    }

    public sealed class BleService
    {
        public BleService(Guid uuid, IReadOnlyList<BleCharacteristic> characteristics)
        {
            Uuid = uuid;
            Characteristics = characteristics;
        }

        public Guid Uuid { get; }
        public IReadOnlyList<BleCharacteristic> Characteristics { get; }
    }

    public sealed class BleCharacteristic
    {
        public BleCharacteristic(Guid uuid, int handle, GattProperties properties)
        {
            Uuid = uuid;
            Handle = handle;
            Properties = properties;
        }

        public Guid Uuid { get; }
        public int Handle { get; }
        public GattProperties Properties { get; }
    }

    /// <summary>Characteristic properties, with the values used in the Bluetooth specification.</summary>
    [Flags]
    public enum GattProperties
    {
        None = 0,
        Broadcast = 0x01,
        Read = 0x02,
        WriteWithoutResponse = 0x04,
        Write = 0x08,
        Notify = 0x10,
        Indicate = 0x20,
    }

    /// <summary>GATT server that publishes and advertises one service.</summary>
    public interface IGattServer
    {
        /// <summary>Called for each write, one at a time and in order.</summary>
        Func<Guid, byte[], Task>? WriteHandler { get; set; }

        Task StartAsync(
            Guid service, IReadOnlyList<GattCharacteristicSpec> characteristics, CancellationToken cancellationToken);

        Task StopAsync();

        /// <summary>Updates the value of a characteristic and sends it to the subscribed clients.</summary>
        Task NotifyAsync(Guid characteristic, byte[] value);
    }

    public sealed class GattCharacteristicSpec
    {
        public GattCharacteristicSpec(Guid uuid, GattProperties properties, byte[] value)
        {
            Uuid = uuid;
            Properties = properties;
            Value = value;
        }

        public Guid Uuid { get; }
        public GattProperties Properties { get; }

        /// <summary>Initial value.</summary>
        public byte[] Value { get; }
    }

    /// <summary>What a device advertised during a scan.</summary>
    public sealed class BleAdvertisement
    {
        public BleAdvertisement(string address, string? name, IReadOnlyDictionary<ushort, byte[]> manufacturerData)
        {
            Address = address;
            Name = name;
            ManufacturerData = manufacturerData;
        }

        public string Address { get; }
        public string? Name { get; }

        /// <summary>Manufacturer data by company id.</summary>
        public IReadOnlyDictionary<ushort, byte[]> ManufacturerData { get; }
    }

    internal static class BleAddress
    {
        public static ulong Parse(string address)
        {
            var parts = address.Trim().Split(':', '-');
            if (parts.Length != 6 || !parts.All(p => p.Length == 2 && p.All(char.IsAsciiHexDigit)))
                throw new ArgumentException($"'{address}' is not a BLE address (expected AA:BB:CC:DD:EE:FF)");
            return ulong.Parse(string.Concat(parts), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        }

        public static string Format(ulong address) =>
            string.Join(":", Enumerable.Range(0, 6)
                .Select(i => ((address >> (8 * (5 - i))) & 0xFF).ToString("X2", CultureInfo.InvariantCulture)));
    }
}
