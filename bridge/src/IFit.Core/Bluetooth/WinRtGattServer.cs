using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace IFit.Bluetooth
{
    /// <summary>
    /// GATT server that uses the Windows Bluetooth APIs. It is advertised under the name of the PC:
    /// using another one would mean renaming the system's Bluetooth adapter.
    /// </summary>
    public sealed class WinRtGattServer : IGattServer
    {
        private const byte InvalidOffsetError = 0x07;
        private static readonly TimeSpan AdvertisingTimeout = TimeSpan.FromSeconds(10);

        private readonly SemaphoreSlim _writeGate = new SemaphoreSlim(1, 1);
        private readonly Dictionary<Guid, Entry> _entries = new Dictionary<Guid, Entry>();
        private GattServiceProvider? _provider;

        public Func<Guid, byte[], Task>? WriteHandler { get; set; }

        public async Task StartAsync(
            Guid service, IReadOnlyList<GattCharacteristicSpec> characteristics, CancellationToken cancellationToken)
        {
            if (_provider != null)
                throw new InvalidOperationException("The server is already running");

            var created = await GattServiceProvider.CreateAsync(service).AsTask(cancellationToken).ConfigureAwait(false);
            if (created.Error != BluetoothError.Success)
                throw new IFitException($"Could not create the GATT service: {created.Error}");
            var provider = created.ServiceProvider;

            foreach (var spec in characteristics)
            {
                var result = await provider.Service.CreateCharacteristicAsync(spec.Uuid, new GattLocalCharacteristicParameters
                {
                    CharacteristicProperties = (GattCharacteristicProperties)(uint)spec.Properties,
                    ReadProtectionLevel = GattProtectionLevel.Plain,
                    WriteProtectionLevel = GattProtectionLevel.Plain,
                }).AsTask(cancellationToken).ConfigureAwait(false);
                if (result.Error != BluetoothError.Success)
                    throw new IFitException($"Could not create characteristic {spec.Uuid}: {result.Error}");

                var entry = new Entry(result.Characteristic, spec.Value);
                entry.Characteristic.ReadRequested += (_, args) => OnReadRequested(entry, args);
                entry.Characteristic.WriteRequested += OnWriteRequested;
                _entries[spec.Uuid] = entry;
            }

            _provider = provider;
            try
            {
                await AdvertiseAsync(provider, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await StopAsync().ConfigureAwait(false);
                throw;
            }
        }

        public Task StopAsync()
        {
            var provider = _provider;
            _provider = null;
            _entries.Clear();
            if (provider != null && provider.AdvertisementStatus != GattServiceProviderAdvertisementStatus.Stopped)
                provider.StopAdvertising();
            return Task.CompletedTask;
        }

        public async Task NotifyAsync(Guid characteristic, byte[] value)
        {
            if (!_entries.TryGetValue(characteristic, out var entry))
                throw new InvalidOperationException($"Characteristic {characteristic} is not being served");
            entry.Value = value;
            await entry.Characteristic.NotifyValueAsync(value.AsBuffer()).AsTask().ConfigureAwait(false);
        }

        private static async Task AdvertiseAsync(GattServiceProvider provider, CancellationToken cancellationToken)
        {
            var status = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            provider.AdvertisementStatusChanged += (_, args) =>
            {
                IFitTrace.Debug($"Advertisement status: {args.Status} ({args.Error})");
                // Windows reports Aborted without an error just before Started, so the status alone is not a failure.
                if (args.Error != BluetoothError.Success)
                    status.TrySetException(new IFitException($"Could not advertise the GATT service: {args.Error}"));
                else if (args.Status == GattServiceProviderAdvertisementStatus.Started ||
                         args.Status == GattServiceProviderAdvertisementStatus.StartedWithoutAllAdvertisementData)
                    status.TrySetResult(true);
            };
            provider.StartAdvertising(new GattServiceProviderAdvertisingParameters { IsConnectable = true, IsDiscoverable = true });

            try
            {
                await status.Task.WaitAsync(AdvertisingTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException e)
            {
                throw new TimeoutException(
                    $"Windows did not start advertising the GATT service (status: {provider.AdvertisementStatus})", e);
            }
        }

        private static async void OnReadRequested(Entry entry, GattReadRequestedEventArgs args)
        {
            var deferral = args.GetDeferral();
            try
            {
                var request = await args.GetRequestAsync();
                if (request == null)
                    return;

                // Long values are read in parts.
                var value = entry.Value;
                if (request.Offset > value.Length)
                    request.RespondWithProtocolError(InvalidOffsetError);
                else
                    request.RespondWithValue(value.Skip((int)request.Offset).ToArray().AsBuffer());
            }
            catch (Exception e)
            {
                IFitTrace.Error("Failed to answer a read request", e);
            }
            finally
            {
                deferral.Complete();
            }
        }

        private async void OnWriteRequested(GattLocalCharacteristic sender, GattWriteRequestedEventArgs args)
        {
            var deferral = args.GetDeferral();
            await _writeGate.WaitAsync();
            try
            {
                var request = await args.GetRequestAsync();
                if (request == null)
                    return;

                // Answered first, so that indications sent by the handler follow the write response.
                var value = request.Value.ToArray();
                if (request.Option == GattWriteOption.WriteWithResponse)
                    request.Respond();

                if (WriteHandler != null)
                    await WriteHandler(sender.Uuid, value);
            }
            catch (Exception e)
            {
                IFitTrace.Error("Failed to handle a write request", e);
            }
            finally
            {
                _writeGate.Release();
                deferral.Complete();
            }
        }

        private sealed class Entry
        {
            private volatile byte[] _value;

            public Entry(GattLocalCharacteristic characteristic, byte[] value)
            {
                Characteristic = characteristic;
                _value = value;
            }

            public GattLocalCharacteristic Characteristic { get; }

            public byte[] Value
            {
                get => _value;
                set => _value = value;
            }
        }
    }
}
