using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Bluetooth;

namespace IFit
{
    /// <summary>An iFit device found by a scan.</summary>
    public sealed class IFitDevice
    {
        internal IFitDevice(string address, string? name, ushort companyId, byte[] manufacturerData, string code)
        {
            Address = address;
            Name = name;
            ManufacturerCompanyId = companyId;
            ManufacturerData = manufacturerData;
            Code = code;
        }

        public string Address { get; }
        public string? Name { get; }
        public ushort ManufacturerCompanyId { get; }
        public byte[] ManufacturerData { get; }

        /// <summary>The 4-character BLE code shown on the equipment.</summary>
        public string Code { get; }
    }

    /// <summary>Finds iFit devices in range.</summary>
    public static class IFitScanner
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

        /// <summary>Finds the device that shows a BLE code.</summary>
        /// <exception cref="ArgumentException">The code is not a 4-character hex string.</exception>
        /// <exception cref="TimeoutException">No device with that code was found.</exception>
        public static async Task<IFitDevice> FindAsync(
            string code, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var normalized = NormalizeCode(code);
            var devices = await FindAllAsync(timeout, cancellationToken).ConfigureAwait(false);
            return devices.FirstOrDefault(d => d.Code == normalized)
                ?? throw new TimeoutException("No iFit device found with the provided BLE code");
        }

        public static async Task<IReadOnlyList<IFitDevice>> FindAllAsync(
            TimeSpan? timeout = null, CancellationToken cancellationToken = default)
        {
            var advertisements = await BleScanner.ScanAsync(timeout ?? DefaultTimeout, cancellationToken).ConfigureAwait(false);
            return advertisements.Select(TryCreate).OfType<IFitDevice>().ToList();
        }

        /// <summary>iFit manufacturer data ends with 0xDD and the displayed code, low byte first.</summary>
        internal static IFitDevice? TryCreate(BleAdvertisement advertisement)
        {
            foreach (var item in advertisement.ManufacturerData)
            {
                var data = item.Value;
                if (data.Length < 3 || data[data.Length - 3] != 0xDD)
                    continue;
                var code = Hex.Encode(new[] { data[data.Length - 1], data[data.Length - 2] });
                return new IFitDevice(advertisement.Address, advertisement.Name, item.Key, data, code);
            }

            return null;
        }

        internal static string NormalizeCode(string code)
        {
            var normalized = code.Trim().ToLowerInvariant();
            if (normalized.Length != 4 || !normalized.All(char.IsAsciiHexDigit))
                throw new ArgumentException("BLE code must be a 4-character hex string");
            return normalized;
        }
    }
}
