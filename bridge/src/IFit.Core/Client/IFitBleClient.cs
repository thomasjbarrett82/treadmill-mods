using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Bluetooth;
using IFit.Protocol;

namespace IFit.Client
{
    /// <summary>Timings of <see cref="IFitBleClient"/>.</summary>
    public sealed class IFitClientOptions
    {
        public TimeSpan ResponseTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Pause after each message, so as not to overwhelm the equipment.</summary>
        public TimeSpan WriteDelay { get; set; } = TimeSpan.FromMilliseconds(200);

        /// <summary>Pause between subscribing to responses and sending the first request.</summary>
        public TimeSpan SettleDelay { get; set; } = TimeSpan.FromMilliseconds(600);
    }

    /// <summary>
    /// BLE client for iFit equipment. Without an activation code it can only read values;
    /// with one it can also control the equipment.
    /// </summary>
    public sealed class IFitBleClient : IDisposable
    {
        private static readonly TimeSpan CodeVerificationTimeout = TimeSpan.FromSeconds(2);

        private readonly IBleConnection _connection;
        private readonly IFitClientOptions _options;
        private readonly SemaphoreSlim _requestLock = new SemaphoreSlim(1, 1);
        private PendingResponse? _pending;
        private CancellationTokenSource? _watchCancellation;
        private Task? _watchTask;

        /// <param name="address">BLE address of the equipment.</param>
        /// <param name="activationCode">Activation code in hex; null for read-only access.</param>
        /// <param name="options">Timings; null for the defaults.</param>
        public IFitBleClient(string address, string? activationCode = null, IFitClientOptions? options = null)
            : this(new WinRtBleConnection(address), activationCode, options)
        {
        }

        /// <summary>Creates a client that uses, and owns, the given connection.</summary>
        public IFitBleClient(IBleConnection connection, string? activationCode = null, IFitClientOptions? options = null)
        {
            _connection = connection;
            ActivationCode = activationCode;
            _options = options ?? new IFitClientOptions();
        }

        public string Address => _connection.Address;

        public bool IsConnected => _connection.IsConnected;

        public string? ActivationCode { get; private set; }

        /// <summary>Equipment metadata; null until connected.</summary>
        public EquipmentInformation? EquipmentInformation { get; private set; }

        /// <summary>Values last read by the watch; null until there are any.</summary>
        public IReadOnlyDictionary<string, object>? CurrentValues { get; private set; }

        /// <summary>Connects, reads the equipment metadata and, if there is an activation code, enables control.</summary>
        /// <exception cref="ActivationException">The activation code was not accepted.</exception>
        /// <exception cref="IFitException">The device is unreachable or is not iFit equipment.</exception>
        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            await _connection.ConnectAsync(cancellationToken).ConfigureAwait(false);

            var available = _connection.Services.SelectMany(s => s.Characteristics).Select(c => c.Uuid);
            var missing = new[] { IFitProtocol.RxUuid, IFitProtocol.TxUuid }.Except(available).ToList();
            if (missing.Count > 0)
            {
                await _connection.DisconnectAsync().ConfigureAwait(false);
                throw new IFitException($"Device is not a valid iFit device. Missing UUIDs: {string.Join(", ", missing)}");
            }

            await _connection.StartNotifyAsync(IFitProtocol.RxUuid, OnNotification, cancellationToken).ConfigureAwait(false);
            await Task.Delay(_options.SettleDelay, cancellationToken).ConfigureAwait(false);
            await InitializeAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task DisconnectAsync()
        {
            await StopWatchAsync().ConfigureAwait(false);
            await _connection.DisconnectAsync().ConfigureAwait(false);
        }

        public void Dispose()
        {
            _watchCancellation?.Cancel();
            _connection.Dispose();
        }

        /// <summary>
        /// Tries activation codes until one is accepted, connecting first if needed.
        /// The equipment is left connected and enabled.
        /// </summary>
        /// <param name="codes">Codes to try; null for the known ones.</param>
        /// <param name="maxAttempts">Maximum number of codes to try; null for all.</param>
        /// <exception cref="IFitException">No code was accepted.</exception>
        public async Task<ActivationCode> TryActivationCodesAsync(
            IEnumerable<ActivationCode>? codes = null, int? maxAttempts = null, CancellationToken cancellationToken = default)
        {
            var candidates = (codes ?? Client.ActivationCode.LoadKnown()).Take(maxAttempts ?? int.MaxValue).ToList();
            if (candidates.Count == 0)
                throw new ArgumentException("There are no activation codes to try");

            if (!IsConnected)
                await ConnectAsync(cancellationToken).ConfigureAwait(false);

            for (var i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                IFitTrace.Info($"Trying activation code {i + 1}/{candidates.Count}: {candidate.Model}");
                if (await TryCodeAsync(candidate.Code, cancellationToken).ConfigureAwait(false))
                    return candidate;
                if (!IsConnected)
                {
                    ActivationCode = null;
                    throw new IFitException($"The equipment disconnected after trying {i + 1} activation codes");
                }
            }

            ActivationCode = null;
            throw new IFitException(
                $"Failed to activate equipment. Tried {candidates.Count} codes with no success. " +
                "The device may not be supported or may require a different activation method.");
        }

        /// <summary>Writes values and returns the requested ones, by characteristic name.</summary>
        public async Task<IReadOnlyDictionary<string, object>> WriteAndReadAsync(
            IEnumerable<WriteValue>? writes,
            IEnumerable<CharacteristicDefinition> reads,
            CancellationToken cancellationToken = default)
        {
            var equipment = EquipmentInformation
                ?? throw new InvalidOperationException("Equipment information not available. Connect first.");

            var readList = reads.GroupBy(r => r.Id).Select(g => g.First()).ToList();
            var payload = IFitProtocol.BuildWriteAndReadPayload(equipment, writes ?? new WriteValue[0], readList);
            var response = await SendCommandAsync(Command.WriteAndRead, payload, cancellationToken).ConfigureAwait(false);
            return IFitProtocol.ParseValues(equipment, response, readList);
        }

        /// <summary>Reads characteristics by name. Those the equipment does not support are left out of the result.</summary>
        public Task<IReadOnlyDictionary<string, object>> ReadAsync(
            IEnumerable<string> names, CancellationToken cancellationToken = default) =>
            WriteAndReadAsync(null, names.Select(FindCharacteristic).ToList(), cancellationToken);

        /// <summary>Writes characteristics by name.</summary>
        /// <exception cref="ArgumentException">A name or value is invalid, or not supported by the equipment.</exception>
        public Task WriteAsync(
            IEnumerable<KeyValuePair<string, object>> values, CancellationToken cancellationToken = default)
        {
            var writes = values.Select(v => new WriteValue(FindKnownCharacteristic(v.Key), v.Value)).ToList();
            return WriteAndReadAsync(writes, new CharacteristicDefinition[0], cancellationToken);
        }

        public Task WriteAsync(string name, object value, CancellationToken cancellationToken = default) =>
            WriteAsync(new[] { new KeyValuePair<string, object>(name, value) }, cancellationToken);

        /// <summary>Reads speed, incline, heart rate and mode.</summary>
        public Task<IReadOnlyDictionary<string, object>> ReadCurrentValuesAsync(CancellationToken cancellationToken = default) =>
            ReadAsync(new[] { "Kph", "CurrentKph", "CurrentIncline", "Pulse", "Mode" }, cancellationToken);

        public Task SetSpeedAsync(double kph, CancellationToken cancellationToken = default) =>
            WriteAsync("Kph", kph, cancellationToken);

        public Task SetInclineAsync(double percent, CancellationToken cancellationToken = default) =>
            WriteAsync("Incline", percent, cancellationToken);

        public Task CalibrateInclineAsync(CancellationToken cancellationToken = default) =>
            SendCommandAsync(Command.Calibrate, new byte[] { 0 }, cancellationToken);

        /// <summary>Finds a characteristic by name or numeric id, including unknown ones the equipment reports.</summary>
        /// <exception cref="ArgumentException">There is no such characteristic.</exception>
        public CharacteristicDefinition FindCharacteristic(string nameOrId)
        {
            if (!int.TryParse(nameOrId, out var id))
                return FindKnownCharacteristic(nameOrId);
            if (Characteristics.ById.TryGetValue(id, out var known))
                return known;
            if (EquipmentInformation != null && EquipmentInformation.Characteristics.TryGetValue(id, out var reported))
                return reported;
            throw new ArgumentException($"Unknown characteristic id: {id}");
        }

        /// <summary>
        /// Polls the current values in the background, which also keeps the connection alive.
        /// They are stored in <see cref="CurrentValues"/> and passed to the callback.
        /// </summary>
        public void StartWatch(TimeSpan interval, Func<IReadOnlyDictionary<string, object>, Task>? callback = null)
        {
            if (_watchTask != null && !_watchTask.IsCompleted)
            {
                IFitTrace.Warn("Watch already running");
                return;
            }

            _watchCancellation?.Dispose();
            _watchCancellation = new CancellationTokenSource();
            var cancellationToken = _watchCancellation.Token;
            _watchTask = Task.Run(() => WatchAsync(interval, callback, cancellationToken));
        }

        public async Task StopWatchAsync()
        {
            if (_watchTask == null)
                return;
            _watchCancellation!.Cancel();
            try
            {
                await _watchTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            _watchTask = null;
        }

        private async Task WatchAsync(
            TimeSpan interval, Func<IReadOnlyDictionary<string, object>, Task>? callback, CancellationToken cancellationToken)
        {
            while (true)
            {
                if (!IsConnected)
                {
                    IFitTrace.Warn("Watch stopped: client disconnected");
                    return;
                }

                try
                {
                    var values = await ReadCurrentValuesAsync(cancellationToken).ConfigureAwait(false);
                    CurrentValues = values;
                    if (callback != null)
                        await callback(values).ConfigureAwait(false);
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    IFitTrace.Error($"Watch poll failed: {e.Message}");
                }

                await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            }
        }

        private static CharacteristicDefinition FindKnownCharacteristic(string name)
        {
            if (Characteristics.ByName.TryGetValue(name, out var characteristic))
                return characteristic;

            var similar = Characteristics.All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            throw new ArgumentException($"Unknown characteristic name: '{name}'. " + (similar != null
                ? $"Did you mean '{similar.Name}'?"
                : "Valid names are: " + string.Join(", ", Characteristics.ByName.Keys.OrderBy(k => k, StringComparer.Ordinal))));
        }

        private async Task InitializeAsync(CancellationToken cancellationToken)
        {
            EquipmentInformation = null;
            var response = await SendCommandAsync(Command.EquipmentInformation, null, cancellationToken).ConfigureAwait(false);
            var equipment = (SportsEquipment)response[4];
            if (!Enum.IsDefined(typeof(SportsEquipment), equipment))
                throw new IFitProtocolException($"unsupported equipment type {response[4]}");

            var info = new EquipmentInformation(equipment, IFitProtocol.ParseEquipmentInformation(response));
            EquipmentInformation = info;

            await QueryAsync(Command.SupportedCapabilities, null, r => info.SupportedCapabilities = IFitProtocol.ParseFeatures(r)).ConfigureAwait(false);
            await QueryAsync(Command.SupportedCommands, null, r => info.SupportedCommands = IFitProtocol.ParseFeatures(r)).ConfigureAwait(false);
            await QueryIfSupportedAsync(Command.EquipmentReference, r => info.ReferenceNumber = IFitProtocol.ParseReference(r)).ConfigureAwait(false);
            await QueryIfSupportedAsync(Command.EquipmentFirmware, r => info.FirmwareVersion = IFitProtocol.ParseFirmware(r)).ConfigureAwait(false);
            await QueryIfSupportedAsync(Command.EquipmentSerial, r => info.SerialNumber = IFitProtocol.ParseSerial(r)).ConfigureAwait(false);

            info.Values = await ReadAsync(
                new[] { "MaxIncline", "MinIncline", "MaxKph", "MinKph", "MaxPulse", "Metric" }, cancellationToken).ConfigureAwait(false);

            if (ActivationCode != null)
                await EnableAsync(ActivationCode, cancellationToken).ConfigureAwait(false);

            Task QueryIfSupportedAsync(Command command, Action<byte[]> store)
            {
                if (info.SupportedCommands.Contains((int)command))
                    return QueryAsync(command, new byte[] { 0, 0 }, store);
                IFitTrace.Debug($"Command {command} not supported, skipping");
                return Task.CompletedTask;
            }

            async Task QueryAsync(Command command, byte[]? payload, Action<byte[]> store)
            {
                try
                {
                    store(await SendCommandAsync(command, payload, cancellationToken).ConfigureAwait(false));
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    // This metadata is optional.
                    IFitTrace.Warn($"Could not get {command}: {e.Message}");
                }
            }
        }

        private async Task EnableAsync(string code, CancellationToken cancellationToken)
        {
            var payload = Hex.Decode(code);
            try
            {
                await SendCommandAsync(Command.Enable, payload, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException e)
            {
                throw new ActivationException(
                    "Device did not respond to activation code. The code may be incorrect for this device.", e);
            }
            catch (CommandRejectedException e)
            {
                throw new ActivationException(
                    "Device rejected the activation code. The code is incorrect for this device.", e);
            }
        }

        private async Task<bool> TryCodeAsync(string code, CancellationToken cancellationToken)
        {
            ActivationCode = code;
            try
            {
                await EnableAsync(code, cancellationToken).ConfigureAwait(false);
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    timeout.CancelAfter(CodeVerificationTimeout);
                    await ReadAsync(new[] { "MaxIncline", "MinIncline" }, timeout.Token).ConfigureAwait(false);
                }

                return true;
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                IFitTrace.Debug($"Code verification failed: {e.Message}");
                return false;
            }
        }

        private async Task<byte[]> SendCommandAsync(Command command, byte[]? payload, CancellationToken cancellationToken)
        {
            var request = IFitProtocol.BuildRequest(
                EquipmentInformation?.Equipment ?? SportsEquipment.General, command, payload);
            var response = await SendRequestAsync(request, cancellationToken).ConfigureAwait(false);
            IFitTrace.Debug($"{command} response: {Hex.Encode(response)}");
            IFitProtocol.ParseHeader(response, command);
            return response;
        }

        private async Task<byte[]> SendRequestAsync(byte[] request, CancellationToken cancellationToken)
        {
            await _requestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var pending = new PendingResponse();
                Volatile.Write(ref _pending, pending);

                foreach (var message in MessageFraming.Split(request))
                {
                    await _connection.WriteWithoutResponseAsync(IFitProtocol.TxUuid, message, cancellationToken).ConfigureAwait(false);
                    await Task.Delay(_options.WriteDelay, cancellationToken).ConfigureAwait(false);
                }

                return await pending.Task.WaitAsync(_options.ResponseTimeout, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException e)
            {
                throw new TimeoutException("The equipment did not respond in time", e);
            }
            finally
            {
                Volatile.Write(ref _pending, null);
                _requestLock.Release();
            }
        }

        private void OnNotification(byte[] message) => Volatile.Read(ref _pending)?.Add(message);

        /// <summary>The response to the request in progress. Notifications arrive on other threads.</summary>
        private sealed class PendingResponse
        {
            private readonly ResponseAssembler _assembler = new ResponseAssembler();
            private readonly TaskCompletionSource<byte[]> _completion =
                new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<byte[]> Task => _completion.Task;

            public void Add(byte[] message)
            {
                lock (_assembler)
                {
                    if (_completion.Task.IsCompleted)
                        return;
                    try
                    {
                        var response = _assembler.Add(message);
                        if (response != null)
                            _completion.TrySetResult(response);
                    }
                    catch (IFitProtocolException e)
                    {
                        _completion.TrySetException(e);
                    }
                }
            }
        }
    }

    /// <summary>An activation code and the equipment model it is known to work with.</summary>
    public sealed class ActivationCode
    {
        public ActivationCode(string code, string model)
        {
            Code = code;
            Model = model;
        }

        public string Code { get; }
        public string Model { get; }

        /// <summary>Loads the codes that come with the library.</summary>
        public static IReadOnlyList<ActivationCode> LoadKnown()
        {
            using (var stream = typeof(ActivationCode).Assembly.GetManifestResourceStream("IFit.codes.csv")!)
            using (var reader = new StreamReader(stream))
                return Parse(reader);
        }

        /// <summary>Loads codes from CSV lines of the form <c>code,model[;model...]</c>.</summary>
        public static IReadOnlyList<ActivationCode> Parse(TextReader reader)
        {
            var result = new List<ActivationCode>();
            for (var line = reader.ReadLine(); line != null; line = reader.ReadLine())
            {
                var columns = line.Split(',');
                if (columns.Length >= 2)
                    result.Add(new ActivationCode(columns[0].Trim(), columns[1].Trim().Split(';')[0]));
            }

            return result;
        }
    }
}
