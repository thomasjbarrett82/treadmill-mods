using System;
using System.Linq;
using System.Threading.Tasks;
using IFit.Client;
using IFit.Ftms;
using IFit.Protocol;
using Xunit;

namespace IFit.Tests
{
    public sealed class RelayTests : IAsyncLifetime
    {
        private readonly FakeTreadmill _treadmill = new FakeTreadmill();
        private readonly FakeGattServer _server = new FakeGattServer();
        private readonly FtmsBleRelay _relay;

        public RelayTests()
        {
            var client = new IFitBleClient(_treadmill, FakeTreadmill.ValidCode, FakeTreadmill.FastOptions);
            _relay = new FtmsBleRelay(client, TimeSpan.FromMilliseconds(10), server: _server);
        }

        public Task InitializeAsync() => _relay.StartAsync();

        public Task DisposeAsync() => _relay.StopAsync();

        [Fact]
        public void Serves_the_ranges_of_the_equipment()
        {
            Assert.Equal("50008a070a00", Hex.Encode(_server.Characteristics.Single(c => c.Uuid == FtmsUuids.SupportedSpeedRange).Value));
            Assert.Equal("000096000500", Hex.Encode(_server.Characteristics.Single(c => c.Uuid == FtmsUuids.SupportedInclineRange).Value));
        }

        [Fact]
        public async Task Publishes_treadmill_data()
        {
            _treadmill.Set("CurrentKph", 10);
            _treadmill.Set("CurrentIncline", 5);
            _treadmill.Set("Distance", 1000);
            var expected = Hex.Encode(FtmsEncoding.TreadmillData(10, 5, 1000, null));
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.TreadmillData).Contains(expected));
        }

        [Fact]
        public async Task Sets_targets_and_reports_them()
        {
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.TreadmillData).Count > 1);
            await WriteAsync("02fe01"); // 5.1 km/h
            await WriteAsync("032300"); // 3.5%
            Assert.Equal(new[] { "800201", "800301" }, _server.Sent(FtmsUuids.ControlPoint));

            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.FitnessMachineStatus).Contains("05fe01"));
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.FitnessMachineStatus).Contains("062300"));
            Assert.Equal(5.1, _treadmill.Get("Kph"));
            Assert.Equal(3.5, _treadmill.Get("Incline"));
        }

        [Theory]
        [InlineData("", "800003")]
        [InlineData("00", "800001")]
        [InlineData("01", "800102")]     // Reset is not supported
        [InlineData("80", "808002")]
        [InlineData("02", "800203")]     // No value
        [InlineData("02d007", "800203")] // 20 km/h, above the maximum
        [InlineData("03ceff", "800303")] // -5%, below the minimum
        public async Task Answers_control_point_requests(string request, string response)
        {
            await WriteAsync(request);
            Assert.Equal(new[] { response }, _server.Sent(FtmsUuids.ControlPoint));
            Assert.Equal(0.0, _treadmill.Get("Kph"));
        }

        [Theory]
        [InlineData("07", Mode.Active, "04")]
        [InlineData("0801", Mode.Idle, "0201")]
        [InlineData("0802", Mode.Pause, "0202")]
        [InlineData("08", Mode.Pause, "0202")]
        public async Task Starts_and_stops(string request, Mode mode, string status)
        {
            _treadmill.Set("Mode", Mode.Settings); // Has no FTMS status, so everything sent is due to the request
            await WriteAsync(request);
            await Wait.UntilAsync(() => (long)_treadmill.Get("Mode") == (long)mode);
            Assert.Contains(status, _server.Sent(FtmsUuids.FitnessMachineStatus));
        }

        /// <summary>A real treadmill (firmware 0.1.06122017.0908) refuses Idle with error 4 while the belt is running.</summary>
        [Theory]
        [InlineData(true)]  // It also refuses Idle while paused
        [InlineData(false)]
        public async Task Stop_halts_a_belt_that_refuses_idle(bool alsoWhilePaused)
        {
            await StartBeltAsync();
            _treadmill.RefuseMode = (current, requested) =>
                requested == Mode.Idle && (current == Mode.Active || alsoWhilePaused);

            await WriteAsync("0801");
            Assert.NotEqual((long)Mode.Active, _treadmill.Get("Mode")); // Already halted when the app gets its answer
            Assert.Equal("800801", _server.Sent(FtmsUuids.ControlPoint).Last());

            var final = alsoWhilePaused ? Mode.Pause : Mode.Idle;
            await Wait.UntilAsync(() => (long)_treadmill.Get("Mode") == (long)final);
            await WaitForUpdatesAsync();
            Assert.Equal("0201", _server.Sent(FtmsUuids.FitnessMachineStatus).Last()); // Stopped, not paused nor started
        }

        [Theory]
        [InlineData("0801")]
        [InlineData("0802")]
        public async Task Failure_to_stop_is_reported(string request)
        {
            await StartBeltAsync();
            _treadmill.RefuseMode = (_, _) => true;
            await WriteAsync(request);
            Assert.Equal("800804", _server.Sent(FtmsUuids.ControlPoint).Last());
            await WaitForUpdatesAsync();
            Assert.Equal("04", _server.Sent(FtmsUuids.FitnessMachineStatus).Last()); // Still running
        }

        [Fact]
        public async Task Stop_is_retried()
        {
            await StartBeltAsync();
            var refusals = 0;
            _treadmill.RefuseMode = (_, requested) => requested == Mode.Pause && refusals++ == 0;
            await WriteAsync("0802");
            Assert.Equal("800801", _server.Sent(FtmsUuids.ControlPoint).Last());
            Assert.Equal((long)Mode.Pause, _treadmill.Get("Mode"));
        }

        [Fact]
        public async Task Stop_succeeds_when_the_belt_is_not_running()
        {
            _treadmill.RefuseMode = (_, _) => true;
            await WriteAsync("0801");
            Assert.Equal("800801", _server.Sent(FtmsUuids.ControlPoint).Last());
        }

        /// <summary>For example, when the treadmill is started from its own console.</summary>
        [Theory]
        [InlineData(Mode.Active, "04", "000d")]
        [InlineData(Mode.Warmup, "04", "0002")]
        [InlineData(Mode.Pause, "0202", "0000")]
        public async Task Reports_mode_changes_of_the_equipment(Mode mode, string status, string training)
        {
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.FitnessMachineStatus).Contains("0201")); // Idle at first
            _treadmill.Set("Mode", mode);
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.TrainingStatus).Contains(training));
            var updates = _server.Sent(FtmsUuids.TreadmillData).Count;
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.TreadmillData).Count > updates + 2);
            Assert.Equal(new[] { "0201", status }, _server.Sent(FtmsUuids.FitnessMachineStatus)); // Once, not on every update
        }

        [Fact]
        public async Task Stop_disconnects()
        {
            await _relay.StopAsync();
            Assert.False(_server.IsRunning);
            Assert.False(_treadmill.IsConnected);
        }

        private async Task StartBeltAsync()
        {
            await WriteAsync("07");
            await Wait.UntilAsync(() => (long)_treadmill.Get("Mode") == (long)Mode.Active);
            await WaitForUpdatesAsync();
        }

        private async Task WaitForUpdatesAsync()
        {
            var updates = _server.Sent(FtmsUuids.TreadmillData).Count;
            await Wait.UntilAsync(() => _server.Sent(FtmsUuids.TreadmillData).Count > updates + 3);
        }

        private Task WriteAsync(string request) => _server.WriteHandler!(FtmsUuids.ControlPoint, Hex.Decode(request));
    }
}
