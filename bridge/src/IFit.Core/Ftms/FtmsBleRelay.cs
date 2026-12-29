using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Bluetooth;
using IFit.Client;
using IFit.Protocol;

namespace IFit.Ftms
{
    /// <summary>
    /// Exposes iFit equipment as a standard Bluetooth fitness machine (FTMS), for apps such as Zwift.
    /// </summary>
    public sealed class FtmsBleRelay
    {
        /// <summary>Smallest change of a target that is reported to clients.</summary>
        private const double TargetChangeThreshold = 0.01;

        private const int StopAttempts = 3;

        private readonly IFitBleClient _client;
        private readonly IGattServer _server;
        private readonly TimeSpan _updateInterval;

        /// <summary>Guards the state below, and keeps the notifications in order.</summary>
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        private FtmsRanges _ranges;
        private double? _lastTargetSpeed;
        private double? _lastTargetIncline;
        private byte[] _lastModeStatus = new byte[0];
        private TrainingStatus _trainingStatus = TrainingStatus.Idle;

        /// <summary>The last request was to stop, so a paused treadmill is reported as stopped.</summary>
        private bool _stopRequested;

        /// <summary>Changes whenever a client changes the mode, which makes the modes read before that obsolete.</summary>
        private int _modeVersion;

        private CancellationTokenSource? _cancellation;
        private Task? _updateTask;

        /// <param name="client">Client for the equipment, not yet connected.</param>
        /// <param name="updateInterval">Time between updates; one second by default.</param>
        /// <param name="ranges">Limits to use for whatever the equipment does not report.</param>
        /// <param name="server">GATT server; the Windows one by default.</param>
        public FtmsBleRelay(
            IFitBleClient client, TimeSpan? updateInterval = null, FtmsRanges? ranges = null, IGattServer? server = null)
        {
            _updateInterval = updateInterval ?? TimeSpan.FromSeconds(1);
            if (_updateInterval <= TimeSpan.Zero)
                throw new ArgumentException("The update interval must be positive");
            _client = client;
            _ranges = ranges ?? new FtmsRanges();
            _server = server ?? new WinRtGattServer();
            _server.WriteHandler = OnWriteAsync;
        }

        /// <summary>Connects to the equipment and starts the FTMS server.</summary>
        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_updateTask != null)
                throw new InvalidOperationException("The relay is already running");

            await _client.ConnectAsync(cancellationToken).ConfigureAwait(false);
            UpdateRangesFromEquipment();

            _cancellation = new CancellationTokenSource();
            await _server.StartAsync(FtmsUuids.Service, BuildCharacteristics(), cancellationToken).ConfigureAwait(false);
            IFitTrace.Info("FTMS server started");

            var token = _cancellation.Token;
            _updateTask = Task.Run(() => UpdateLoopAsync(token));
        }

        /// <summary>Stops the server and disconnects from the equipment.</summary>
        public async Task StopAsync()
        {
            _cancellation?.Cancel();
            try
            {
                if (_updateTask != null)
                    await _updateTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            _updateTask = null;
            try
            {
                await _server.StopAsync().ConfigureAwait(false);
            }
            finally
            {
                await _client.DisconnectAsync().ConfigureAwait(false);
            }

            IFitTrace.Info("FTMS server stopped");
        }

        private IReadOnlyList<GattCharacteristicSpec> BuildCharacteristics() => new[]
        {
            new GattCharacteristicSpec(FtmsUuids.FitnessMachineFeature, GattProperties.Read,
                FtmsEncoding.FitnessMachineFeature(heartRate: false)),
            new GattCharacteristicSpec(FtmsUuids.SupportedSpeedRange, GattProperties.Read, FtmsEncoding.SupportedSpeedRange(_ranges)),
            new GattCharacteristicSpec(FtmsUuids.SupportedInclineRange, GattProperties.Read, FtmsEncoding.SupportedInclineRange(_ranges)),
            new GattCharacteristicSpec(FtmsUuids.TreadmillData, GattProperties.Notify, new byte[0]),
            new GattCharacteristicSpec(FtmsUuids.ControlPoint, GattProperties.Write | GattProperties.Indicate, new byte[1]),
            new GattCharacteristicSpec(FtmsUuids.FitnessMachineStatus, GattProperties.Notify, new byte[1]),
            new GattCharacteristicSpec(FtmsUuids.TrainingStatus, GattProperties.Read | GattProperties.Notify,
                FtmsEncoding.TrainingStatusValue(TrainingStatus.Idle)),
        };

        private void UpdateRangesFromEquipment()
        {
            var values = _client.EquipmentInformation!.Values;
            _ranges = new FtmsRanges(
                GetNumber(values, "MinKph", _ranges.MinKph),
                GetNumber(values, "MaxKph", _ranges.MaxKph),
                GetNumber(values, "MinIncline", _ranges.MinIncline),
                GetNumber(values, "MaxIncline", _ranges.MaxIncline),
                _ranges.SpeedIncrement,
                _ranges.InclineIncrement);
            IFitTrace.Info(
                $"Ranges: speed {_ranges.MinKph} to {_ranges.MaxKph} kph, incline {_ranges.MinIncline} to {_ranges.MaxIncline}%");
        }

        private async Task UpdateLoopAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                try
                {
                    await UpdateAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    IFitTrace.Error($"Failed to update the treadmill data: {e.Message}");
                }

                await Task.Delay(_updateInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>Reads the equipment and notifies the clients.</summary>
        private async Task UpdateAsync(CancellationToken cancellationToken)
        {
            var modeVersion = Volatile.Read(ref _modeVersion);
            var values = await _client.ReadAsync(
                new[] { "CurrentKph", "Kph", "CurrentIncline", "Incline", "Distance", "Mode" }, cancellationToken).ConfigureAwait(false);

            var targetSpeed = GetNumber(values, "Kph", 0);
            var targetIncline = GetNumber(values, "Incline", 0);
            var speed = GetNumber(values, "CurrentKph", 0);
            var incline = GetNumber(values, "CurrentIncline", 0);

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await _server.NotifyAsync(FtmsUuids.TreadmillData, FtmsEncoding.TreadmillData(
                    speed != 0 ? speed : targetSpeed,
                    incline != 0 ? incline : targetIncline,
                    GetNumber(values, "Distance", 0),
                    heartRate: null)).ConfigureAwait(false);

                if (HasChanged(_lastTargetSpeed, targetSpeed))
                    await NotifyStatusAsync(FtmsEncoding.StatusTargetSpeedChanged(targetSpeed)).ConfigureAwait(false);
                if (HasChanged(_lastTargetIncline, targetIncline))
                    await NotifyStatusAsync(FtmsEncoding.StatusTargetInclineChanged(targetIncline)).ConfigureAwait(false);
                _lastTargetSpeed = targetSpeed;
                _lastTargetIncline = targetIncline;

                if (values.TryGetValue("Mode", out var mode) && modeVersion == Volatile.Read(ref _modeVersion))
                    await UpdateModeAsync((Mode)(long)mode).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private static bool HasChanged(double? previous, double current) =>
            previous.HasValue && Math.Abs(current - previous.Value) > TargetChangeThreshold;

        private Task UpdateModeAsync(Mode mode)
        {
            if (mode != Mode.Pause)
                _stopRequested = false;
            else if (_stopRequested)
                mode = Mode.Idle;

            switch (mode)
            {
                case Mode.Active:
                    return SetModeStatusAsync(FtmsEncoding.StatusStarted(), TrainingStatus.ManualMode);
                case Mode.Warmup:
                    return SetModeStatusAsync(FtmsEncoding.StatusStarted(), TrainingStatus.WarmingUp);
                case Mode.Pause:
                    return SetModeStatusAsync(FtmsEncoding.StatusStopped(isPause: true), TrainingStatus.Other);
                case Mode.Idle:
                case Mode.Summary:
                    return SetModeStatusAsync(FtmsEncoding.StatusStopped(isPause: false), TrainingStatus.Idle);
                case Mode.MissingSafetyKey:
                    return SetModeStatusAsync(FtmsEncoding.StatusSafetyKey(), TrainingStatus.Idle);
                default:
                    return Task.CompletedTask;
            }
        }

        /// <summary>Notifies the machine and training status, if they changed.</summary>
        private async Task SetModeStatusAsync(byte[] status, TrainingStatus training)
        {
            if (!status.SequenceEqual(_lastModeStatus))
            {
                _lastModeStatus = status;
                await NotifyStatusAsync(status).ConfigureAwait(false);
            }

            if (training != _trainingStatus)
            {
                _trainingStatus = training;
                await _server.NotifyAsync(FtmsUuids.TrainingStatus, FtmsEncoding.TrainingStatusValue(training)).ConfigureAwait(false);
            }
        }

        private Task NotifyStatusAsync(byte[] status) => _server.NotifyAsync(FtmsUuids.FitnessMachineStatus, status);

        private async Task OnWriteAsync(Guid characteristic, byte[] value)
        {
            IFitTrace.Debug($"Write to {characteristic}: {Hex.Encode(value)}");
            if (characteristic != FtmsUuids.ControlPoint)
                return;

            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                await HandleControlPointAsync(value).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private Task HandleControlPointAsync(byte[] value)
        {
            if (value.Length == 0)
                return RespondAsync(0, ControlPointResult.InvalidParameter);

            switch ((ControlPointOpcode)value[0])
            {
                case ControlPointOpcode.RequestControl:
                    // Some clients wait for the first data before they finish connecting.
                    RunInBackground("update treadmill data", UpdateAsync);
                    return RespondAsync(value[0], ControlPointResult.Success);
                case ControlPointOpcode.SetTargetSpeed:
                    return SetTargetAsync(value, "Kph", v => BitConverter.ToUInt16(v, 1) / 100.0, _ranges.MinKph, _ranges.MaxKph);
                case ControlPointOpcode.SetTargetIncline:
                    return SetTargetAsync(value, "Incline", v => BitConverter.ToInt16(v, 1) / 10.0, _ranges.MinIncline, _ranges.MaxIncline);
                case ControlPointOpcode.StartOrResume:
                    return StartBeltAsync(value[0]);
                case ControlPointOpcode.StopOrPause:
                    // The second byte is 1 to stop and 2 to pause.
                    return StopBeltAsync(value[0], isPause: value.Length < 2 || value[1] != 1);
                default:
                    IFitTrace.Warn($"Unsupported control point opcode 0x{value[0]:x2}");
                    return RespondAsync(value[0], ControlPointResult.OpCodeNotSupported);
            }
        }

        private async Task StartBeltAsync(byte opcode)
        {
            IFitTrace.Info("Client requested start");
            _stopRequested = false;
            Interlocked.Increment(ref _modeVersion);
            RunInBackground("start", token => _client.WriteAsync("Mode", Mode.Active, token));
            await RespondAsync(opcode, ControlPointResult.Success).ConfigureAwait(false);
            await SetModeStatusAsync(FtmsEncoding.StatusStarted(), TrainingStatus.WarmingUp).ConfigureAwait(false);
        }

        /// <summary>
        /// Halts the belt, and only then tells the client that it did. Stopping also begins with a pause, because
        /// some treadmills refuse to go from active to idle.
        /// </summary>
        private async Task StopBeltAsync(byte opcode, bool isPause)
        {
            IFitTrace.Info(isPause ? "Client requested pause" : "Client requested stop");
            Interlocked.Increment(ref _modeVersion);
            if (!await TryHaltAsync(_cancellation!.Token).ConfigureAwait(false))
            {
                IFitTrace.Error("The equipment did not stop. Use its console or the safety key.");
                await RespondAsync(opcode, ControlPointResult.OperationFailed).ConfigureAwait(false);
                return;
            }

            _stopRequested = !isPause;
            Interlocked.Increment(ref _modeVersion);
            if (!isPause)
                RunInBackground("end the workout", EndWorkoutAsync);

            await RespondAsync(opcode, ControlPointResult.Success).ConfigureAwait(false);
            await SetModeStatusAsync(
                FtmsEncoding.StatusStopped(isPause), isPause ? TrainingStatus.Other : TrainingStatus.Idle).ConfigureAwait(false);
        }

        private async Task<bool> TryHaltAsync(CancellationToken cancellationToken)
        {
            for (var attempt = 1; attempt <= StopAttempts; attempt++)
            {
                try
                {
                    await _client.WriteAsync("Mode", Mode.Pause, cancellationToken).ConfigureAwait(false);
                    return true;
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    IFitTrace.Warn($"Attempt {attempt} to pause failed: {e.Message}");
                }

                try
                {
                    // The pause may have been refused because the belt is not running.
                    var values = await _client.ReadAsync(new[] { "Mode" }, cancellationToken).ConfigureAwait(false);
                    if (values.TryGetValue("Mode", out var mode) &&
                        (Mode)(long)mode is Mode.Idle or Mode.Pause or Mode.Summary or Mode.MissingSafetyKey)
                        return true;
                }
                catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                {
                    IFitTrace.Warn($"Could not read the mode: {e.Message}");
                }
            }

            return false;
        }

        private async Task EndWorkoutAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _client.WriteAsync("Mode", Mode.Idle, cancellationToken).ConfigureAwait(false);
            }
            catch (CommandRejectedException e)
            {
                // Harmless: the belt is already still.
                IFitTrace.Info($"The equipment stays paused instead of going idle: {e.Message}");
            }
        }

        private Task SetTargetAsync(byte[] request, string name, Func<byte[], double> decode, double min, double max)
        {
            if (request.Length < 3)
            {
                IFitTrace.Warn($"Target {name} request is too short");
                return RespondAsync(request[0], ControlPointResult.InvalidParameter);
            }

            var target = decode(request);
            if (target < min || target > max)
            {
                IFitTrace.Warn($"Target {name} {target} is out of range ({min} to {max})");
                return RespondAsync(request[0], ControlPointResult.InvalidParameter);
            }

            IFitTrace.Info($"Setting target {name} to {target}");
            RunInBackground($"set {name}", token => _client.WriteAsync(name, target, token));
            return RespondAsync(request[0], ControlPointResult.Success);
        }

        private Task RespondAsync(byte opcode, ControlPointResult result) =>
            _server.NotifyAsync(FtmsUuids.ControlPoint, FtmsEncoding.ControlPointResponse(opcode, result));

        /// <summary>Talking to the equipment takes too long to keep the FTMS client waiting.</summary>
        private async void RunInBackground(string description, Func<CancellationToken, Task> action)
        {
            var cancellationToken = _cancellation!.Token;
            try
            {
                await action(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (!cancellationToken.IsCancellationRequested)
                    IFitTrace.Error($"Failed to {description}", e);
            }
        }

        private static double GetNumber(IReadOnlyDictionary<string, object> values, string name, double fallback) =>
            values.TryGetValue(name, out var value) ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : fallback;
    }
}
