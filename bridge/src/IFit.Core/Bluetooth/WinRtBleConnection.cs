using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;

namespace IFit.Bluetooth
{
    /// <summary>GATT client connection that uses the Windows Bluetooth APIs.</summary>
    public sealed class WinRtBleConnection : IBleConnection
    {
        private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(10);

        // Windows can take 20 to 30 seconds to drop the stale connection of a process that was killed.
        private static readonly TimeSpan DiscoveryTimeout = TimeSpan.FromSeconds(35);

        private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(600);
        private const int MaxDiscoveries = 3;

        private readonly ulong _address;
        private readonly List<GattDeviceService> _gattServices = new List<GattDeviceService>();
        private readonly Dictionary<Guid, GattCharacteristic> _characteristics = new Dictionary<Guid, GattCharacteristic>();
        private readonly Dictionary<Guid, TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs>> _handlers =
            new Dictionary<Guid, TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs>>();

        private BluetoothLEDevice? _device;
        private GattSession? _session;
        private volatile bool _servicesChanged;

        /// <exception cref="ArgumentException">The address is not valid.</exception>
        public WinRtBleConnection(string address)
        {
            _address = BleAddress.Parse(address);
            Address = BleAddress.Format(_address);
        }

        public string Address { get; }

        public bool IsConnected => _device?.ConnectionStatus == BluetoothConnectionStatus.Connected;

        public IReadOnlyList<BleService> Services { get; private set; } = new BleService[0];

        /// <summary>Negotiated MTU, or 0 when not connected.</summary>
        public int MaxPduSize => _session?.MaxPduSize ?? 0;

        public async Task ConnectAsync(CancellationToken cancellationToken)
        {
            Close();
            try
            {
                // Windows needs the address type (public or random) of devices it does not know yet.
                var type = await BleScanner.FindAddressTypeAsync(_address, ScanTimeout, cancellationToken).ConfigureAwait(false);
                _device = type.HasValue
                    ? await BluetoothLEDevice.FromBluetoothAddressAsync(_address, type.Value).AsTask(cancellationToken).ConfigureAwait(false)
                    : await BluetoothLEDevice.FromBluetoothAddressAsync(_address).AsTask(cancellationToken).ConfigureAwait(false);
                if (_device == null)
                    throw new IFitException($"Device {Address} was not found");

                _device.GattServicesChanged += OnServicesChanged;
                _session = await GattSession.FromDeviceIdAsync(_device.BluetoothDeviceId).AsTask(cancellationToken).ConfigureAwait(false);
                _session.MaintainConnection = true;

                // The device may reconfigure its services after connecting, which invalidates the ones already found.
                for (var i = 0; i < MaxDiscoveries; i++)
                {
                    _servicesChanged = false;
                    await DiscoverAsync(cancellationToken).ConfigureAwait(false);
                    await Task.Delay(SettleDelay, cancellationToken).ConfigureAwait(false);
                    if (!_servicesChanged)
                        break;
                }
            }
            catch
            {
                Close();
                throw;
            }
        }

        public async Task DisconnectAsync()
        {
            try
            {
                foreach (var uuid in _handlers.Keys.ToList())
                    await StopNotifyAsync(uuid).ConfigureAwait(false);
            }
            finally
            {
                Close();
            }
        }

        public async Task<byte[]> ReadAsync(Guid characteristic, CancellationToken cancellationToken)
        {
            var result = await Get(characteristic).ReadValueAsync(BluetoothCacheMode.Uncached)
                .AsTask(cancellationToken).ConfigureAwait(false);
            EnsureSuccess(result.Status, result.ProtocolError, "Read", characteristic);
            return result.Value.ToArray();
        }

        public async Task WriteWithoutResponseAsync(Guid characteristic, byte[] value, CancellationToken cancellationToken)
        {
            var result = await Get(characteristic)
                .WriteValueWithResultAsync(value.AsBuffer(), GattWriteOption.WriteWithoutResponse)
                .AsTask(cancellationToken).ConfigureAwait(false);
            EnsureSuccess(result.Status, result.ProtocolError, "Write", characteristic);
        }

        public async Task StartNotifyAsync(Guid characteristic, Action<byte[]> handler, CancellationToken cancellationToken)
        {
            var gatt = Get(characteristic);
            if (_handlers.ContainsKey(characteristic))
                throw new InvalidOperationException($"Notifications of {characteristic} are already enabled");

            var mode = gatt.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify)
                ? GattClientCharacteristicConfigurationDescriptorValue.Notify
                : GattClientCharacteristicConfigurationDescriptorValue.Indicate;

            TypedEventHandler<GattCharacteristic, GattValueChangedEventArgs> onChanged =
                (_, args) => handler(args.CharacteristicValue.ToArray());
            gatt.ValueChanged += onChanged;
            _handlers[characteristic] = onChanged;

            var result = await gatt.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(mode)
                .AsTask(cancellationToken).ConfigureAwait(false);
            EnsureSuccess(result.Status, result.ProtocolError, "Subscribe", characteristic);
        }

        public async Task StopNotifyAsync(Guid characteristic)
        {
            if (!_handlers.TryGetValue(characteristic, out var handler))
                return;
            _handlers.Remove(characteristic);

            var gatt = Get(characteristic);
            gatt.ValueChanged -= handler;
            if (!IsConnected)
                return;

            try
            {
                await gatt.WriteClientCharacteristicConfigurationDescriptorWithResultAsync(
                    GattClientCharacteristicConfigurationDescriptorValue.None).AsTask().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                // The device may have just disconnected, which also ends the subscription.
                IFitTrace.Debug($"Could not unsubscribe from {characteristic}: {e.Message}");
            }
        }

        public void Dispose() => Close();

        private void OnServicesChanged(BluetoothLEDevice sender, object args) => _servicesChanged = true;

        private async Task DiscoverAsync(CancellationToken cancellationToken)
        {
            var elapsed = Stopwatch.StartNew();
            while (true)
            {
                var status = await TryDiscoverAsync(cancellationToken).ConfigureAwait(false);
                if (status == GattCommunicationStatus.Success)
                    return;
                if (status != GattCommunicationStatus.Unreachable || elapsed.Elapsed > DiscoveryTimeout)
                    throw new IFitException($"Could not connect to {Address}: {status}");
                IFitTrace.Debug($"{Address} is unreachable, retrying");
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<GattCommunicationStatus> TryDiscoverAsync(CancellationToken cancellationToken)
        {
            ReleaseServices();
            var found = await _device!.GetGattServicesAsync(BluetoothCacheMode.Uncached)
                .AsTask(cancellationToken).ConfigureAwait(false);
            if (found.Status != GattCommunicationStatus.Success)
                return found.Status;
            _gattServices.AddRange(found.Services);

            var services = new List<BleService>();
            foreach (var service in _gattServices)
            {
                var result = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached)
                    .AsTask(cancellationToken).ConfigureAwait(false);

                // Windows keeps some services, such as HID, to itself.
                if (result.Status == GattCommunicationStatus.AccessDenied)
                    IFitTrace.Debug($"Access denied to service {service.Uuid}");
                else if (result.Status != GattCommunicationStatus.Success)
                    return result.Status;

                var characteristics = result.Status == GattCommunicationStatus.Success
                    ? result.Characteristics.ToList()
                    : new List<GattCharacteristic>();
                foreach (var characteristic in characteristics)
                    _characteristics[characteristic.Uuid] = characteristic;

                services.Add(new BleService(service.Uuid, characteristics
                    .Select(c => new BleCharacteristic(c.Uuid, c.AttributeHandle, (GattProperties)((int)c.CharacteristicProperties & 0x3F)))
                    .ToList()));
            }

            Services = services;
            return GattCommunicationStatus.Success;
        }

        private GattCharacteristic Get(Guid uuid) =>
            _characteristics.TryGetValue(uuid, out var characteristic)
                ? characteristic
                : throw new IFitException(_device == null ? "Not connected" : $"Characteristic {uuid} not found");

        private void EnsureSuccess(GattCommunicationStatus status, byte? protocolError, string operation, Guid characteristic)
        {
            if (status == GattCommunicationStatus.Success)
                return;
            var detail = protocolError.HasValue ? $" (error 0x{protocolError.Value:x2})" : "";
            throw new IFitException($"{operation} of {characteristic} failed: {status}{detail}");
        }

        private void ReleaseServices()
        {
            _characteristics.Clear();
            foreach (var service in _gattServices)
                service.Dispose();
            _gattServices.Clear();
            Services = new BleService[0];
        }

        /// <summary>Releases every WinRT object; Windows only disconnects once all of them are gone.</summary>
        private void Close()
        {
            foreach (var item in _handlers)
            {
                if (_characteristics.TryGetValue(item.Key, out var characteristic))
                    characteristic.ValueChanged -= item.Value;
            }

            _handlers.Clear();
            ReleaseServices();
            _session?.Dispose();
            _session = null;
            if (_device != null)
            {
                _device.GattServicesChanged -= OnServicesChanged;
                _device.Dispose();
                _device = null;
            }
        }
    }
}
