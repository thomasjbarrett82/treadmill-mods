using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;

namespace IFit.Bluetooth
{
    /// <summary>Scans for BLE advertisements.</summary>
    public static class BleScanner
    {
        /// <summary>Listens for the whole duration and returns every device seen.</summary>
        public static async Task<IReadOnlyList<BleAdvertisement>> ScanAsync(
            TimeSpan duration, CancellationToken cancellationToken = default)
        {
            var devices = new Dictionary<ulong, (string? Name, Dictionary<ushort, byte[]> Data)>();

            await WatchAsync(duration, args =>
            {
                // Name and manufacturer data can come in separate packets (advertisement and scan response).
                if (!devices.TryGetValue(args.BluetoothAddress, out var device))
                    device = (null, new Dictionary<ushort, byte[]>());
                if (!string.IsNullOrEmpty(args.Advertisement.LocalName))
                    device.Name = args.Advertisement.LocalName;
                foreach (var item in args.Advertisement.ManufacturerData)
                    device.Data[item.CompanyId] = item.Data.ToArray();
                devices[args.BluetoothAddress] = device;
                return false;
            }, cancellationToken).ConfigureAwait(false);

            return devices
                .Select(d => new BleAdvertisement(BleAddress.Format(d.Key), d.Value.Name, d.Value.Data))
                .ToList();
        }

        /// <summary>Waits for a device to advertise and returns its address type, or null if it is not seen.</summary>
        internal static async Task<BluetoothAddressType?> FindAddressTypeAsync(
            ulong address, TimeSpan timeout, CancellationToken cancellationToken)
        {
            BluetoothAddressType? result = null;
            await WatchAsync(timeout, args =>
            {
                if (args.BluetoothAddress != address)
                    return false;
                result = args.BluetoothAddressType;
                return true;
            }, cancellationToken).ConfigureAwait(false);
            return result;
        }

        /// <summary>Runs a watcher until the duration elapses or the callback returns true.</summary>
        private static async Task WatchAsync(
            TimeSpan duration,
            Func<BluetoothLEAdvertisementReceivedEventArgs, bool> onReceived,
            CancellationToken cancellationToken)
        {
            var finished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var gate = new object();
            var active = true;
            var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };

            watcher.Received += (_, args) =>
            {
                lock (gate)
                {
                    if (!active)
                        return;
                    try
                    {
                        if (onReceived(args))
                            finished.TrySetResult(true);
                    }
                    catch (Exception e)
                    {
                        finished.TrySetException(e);
                    }
                }
            };
            watcher.Stopped += (_, args) =>
            {
                if (args.Error != BluetoothError.Success)
                    finished.TrySetException(new IFitException($"Bluetooth scan failed ({args.Error}). Is Bluetooth turned on?"));
            };

            watcher.Start();
            try
            {
                using (var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    await Task.WhenAny(finished.Task, Task.Delay(duration, timer.Token)).ConfigureAwait(false);
                    timer.Cancel();
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (finished.Task.IsCompleted)
                    await finished.Task.ConfigureAwait(false);
            }
            finally
            {
                lock (gate)
                    active = false;
                if (watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started)
                    watcher.Stop();
            }
        }
    }
}
