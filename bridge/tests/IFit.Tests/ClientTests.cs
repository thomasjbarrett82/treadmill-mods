using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using IFit.Client;
using IFit.Protocol;
using Xunit;

namespace IFit.Tests
{
    public class ClientTests
    {
        private readonly FakeTreadmill _treadmill = new FakeTreadmill();

        private IFitBleClient CreateClient(string? code = null) => new IFitBleClient(_treadmill, code, FakeTreadmill.FastOptions);

        [Fact]
        public async Task Connect_reads_metadata()
        {
            var client = CreateClient();
            await client.ConnectAsync();

            var info = client.EquipmentInformation!;
            Assert.Equal(SportsEquipment.Treadmill, info.Equipment);
            Assert.Equal(new[] { 65, 66 }, info.SupportedCapabilities);
            Assert.Equal(392748, info.ReferenceNumber);
            Assert.Equal("0.1.0908", info.FirmwareVersion);
            Assert.Equal("AB1234", info.SerialNumber);
            Assert.Equal(19.3, info.Values["MaxKph"]);
            Assert.Equal(false, info.Values["Metric"]);
            Assert.False(_treadmill.Enabled);
        }

        [Fact]
        public async Task Connect_enables_with_the_right_code_only()
        {
            await CreateClient(FakeTreadmill.ValidCode).ConnectAsync();
            Assert.True(_treadmill.Enabled);
            await Assert.ThrowsAsync<ActivationException>(() => CreateClient("0000").ConnectAsync());
        }

        [Fact]
        public async Task Connect_rejects_other_devices()
        {
            _treadmill.HasIFitService = false;
            await Assert.ThrowsAsync<IFitException>(() => CreateClient().ConnectAsync());
            Assert.False(_treadmill.IsConnected);
        }

        [Fact]
        public async Task Connect_rejects_unsupported_equipment()
        {
            _treadmill.EquipmentType = 7;
            await Assert.ThrowsAsync<IFitProtocolException>(() => CreateClient().ConnectAsync());
        }

        [Fact]
        public async Task Values_round_trip()
        {
            var client = CreateClient();
            await client.ConnectAsync();
            await client.WriteAsync(new Dictionary<string, object> { ["Mode"] = Mode.Active, ["Incline"] = 2.5, ["Kph"] = 5.1 });
            _treadmill.Set("Pulse", new PulseReading(120, source: PulseSource.Ble));

            var values = await client.ReadAsync(new[] { "Pulse", "12", "Kph", "Incline", "Kph" });
            Assert.Equal(5.1, values["Kph"]);
            Assert.Equal(2.5, values["Incline"]);
            Assert.Equal(2L, values["Mode"]);
            Assert.Equal(120, ((PulseReading)values["Pulse"]).Pulse);
        }

        /// <summary>Truncating instead of rounding would send 5.09 for 5.1.</summary>
        [Fact]
        public void Every_speed_step_is_encoded_exactly()
        {
            var buffer = new byte[2];
            for (var i = 0; i <= 300; i++)
            {
                ValueConverter.Hundredths.Encode(buffer, 0, i / 10.0);
                Assert.Equal(i * 10, BitConverter.ToUInt16(buffer, 0));
            }
        }

        [Theory]
        [InlineData("Kph", -1.0)]
        [InlineData("Kph", 1000.0)]
        [InlineData("Kph", double.NaN)]
        [InlineData("Kph", "fast")]
        [InlineData("kph", 1.0)]
        [InlineData("Volume", 5)] // Known, but not supported by this treadmill
        [InlineData("Pulse", 100)]
        public async Task Invalid_writes_are_rejected(string name, object value)
        {
            var client = CreateClient();
            await client.ConnectAsync();
            await Assert.ThrowsAsync<ArgumentException>(() => client.WriteAsync(name, value));
        }

        [Fact]
        public async Task Unsupported_reads_are_left_out()
        {
            var client = CreateClient();
            await client.ConnectAsync();
            var values = await client.ReadAsync(new[] { "Volume", "MaxKph" });
            Assert.Equal(new[] { "MaxKph" }, values.Keys);
        }

        [Fact]
        public async Task Characteristics_of_unknown_size_are_read_alone()
        {
            _treadmill.UnknownIds.Add(120);
            var client = CreateClient();
            await client.ConnectAsync();
            Assert.Equal(new byte[] { 0xCA, 0xFE, 0x01 }, (await client.ReadAsync(new[] { "120" }))["Unknown_120"]);
            await Assert.ThrowsAsync<ArgumentException>(() => client.ReadAsync(new[] { "120", "Kph" }));
        }

        [Fact]
        public async Task Recovers_after_timeouts_and_corrupt_responses()
        {
            var client = CreateClient();
            await client.ConnectAsync();

            _treadmill.IgnoreRequests = true;
            await Assert.ThrowsAsync<TimeoutException>(() => client.ReadCurrentValuesAsync());
            using (var cancellation = new CancellationTokenSource(50))
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ReadCurrentValuesAsync(cancellation.Token));
            _treadmill.IgnoreRequests = false;

            _treadmill.CorruptChecksum = true;
            await Assert.ThrowsAsync<IFitProtocolException>(() => client.ReadCurrentValuesAsync());
            _treadmill.CorruptChecksum = false;

            Assert.Equal(5, (await client.ReadCurrentValuesAsync()).Count);
        }

        [Fact]
        public async Task Concurrent_requests_do_not_mix()
        {
            var client = CreateClient();
            await client.ConnectAsync();
            var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => client.ReadAsync(new[] { i % 2 == 0 ? "MaxKph" : "MinKph" })));
            Assert.All(results.Where((_, i) => i % 2 == 0), r => Assert.Equal(19.3, r["MaxKph"]));
            Assert.All(results.Where((_, i) => i % 2 == 1), r => Assert.Equal(0.8, r["MinKph"]));
        }

        [Fact]
        public async Task Finds_the_activation_code()
        {
            var codes = new[] { new ActivationCode("00ff", "a"), new ActivationCode(FakeTreadmill.ValidCode, "b"), new ActivationCode("01", "c") };
            var client = CreateClient();
            Assert.Equal("b", (await client.TryActivationCodesAsync(codes)).Model);
            Assert.Equal(FakeTreadmill.ValidCode, client.ActivationCode);
            await Assert.ThrowsAsync<IFitException>(() => client.TryActivationCodesAsync(codes, maxAttempts: 1));
            Assert.Null(client.ActivationCode);
        }

        [Fact]
        public void Known_codes_are_valid()
        {
            var codes = ActivationCode.LoadKnown();
            Assert.Equal(45, codes.Count);
            Assert.All(codes, c => Assert.Equal(36, Hex.Decode(c.Code).Length));
            Assert.All(codes, c => Assert.DoesNotContain(";", c.Model));
        }

        [Fact]
        public async Task Watch_polls_until_stopped()
        {
            var client = CreateClient();
            await client.ConnectAsync();
            var count = 0;
            client.StartWatch(TimeSpan.FromMilliseconds(5), _ =>
            {
                Interlocked.Increment(ref count);
                return Task.CompletedTask;
            });
            await Wait.UntilAsync(() => count >= 3);
            await client.DisconnectAsync();
            var final = count;
            await Task.Delay(50);
            Assert.Equal(final, count);
            Assert.NotNull(client.CurrentValues);
        }
    }
}
