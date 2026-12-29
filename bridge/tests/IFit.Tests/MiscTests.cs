using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using IFit.Bluetooth;
using IFit.Cli;
using IFit.Interceptor;
using IFit.Protocol;
using Xunit;

namespace IFit.Tests
{
    public class MiscTests
    {
        [Theory]
        [InlineData("0400ee4490ea42a8f456b62c88e25ad03c8e1e94e07af278c446c67cf872eaa080020000")]
        [InlineData("abcd")]
        [InlineData("0011223344556677")]
        [InlineData("00112233445566778899aabbccddeeff1011")]
        public async Task Interceptor_captures_and_forwards(string code)
        {
            var forwarded = new List<string>();
            var interceptor = new ActivationCodeInterceptor(r =>
            {
                forwarded.Add(Hex.Encode(r));
                return Task.CompletedTask;
            });

            var request = IFitProtocol.BuildRequest(SportsEquipment.General, Command.Enable, Hex.Decode(code));
            foreach (var message in MessageFraming.Split(request))
                await interceptor.HandleAppWriteAsync(message);

            Assert.Equal(code, interceptor.ActivationCode);
            Assert.Equal(new[] { Hex.Encode(request) }, forwarded);
        }

        /// <summary>Responses of a real treadmill. The one for commands announces 9 ids but has only 7.</summary>
        [Theory]
        [InlineData("0104020d040d880209829083718984954c", new[] { 0x82, 0x90, 0x83, 0x71, 0x89, 0x84, 0x95 })]
        [InlineData("01040212041280020c4c47434d4e5440464f51414212", new[] { 76, 71, 67, 77, 78, 84, 64, 70, 79, 81, 65, 66 })]
        public void Feature_lists_do_not_include_the_checksum(string response, int[] expected) =>
            Assert.Equal(expected, IFitProtocol.ParseFeatures(Hex.Decode(response)));

        [Fact]
        public void Recognizes_iFit_advertisements()
        {
            var data = new Dictionary<ushort, byte[]> { [1] = new byte[] { 1, 2, 3, 4 }, [0xFFFF] = new byte[] { 9, 0xDD, 0x2b, 0x1a } };
            var device = IFitScanner.TryCreate(new BleAdvertisement("AA:BB:CC:DD:EE:FF", "T", data))!;
            Assert.Equal("1a2b", device.Code);
            Assert.Equal(0xFFFF, device.ManufacturerCompanyId);

            data.Remove(0xFFFF);
            Assert.Null(IFitScanner.TryCreate(new BleAdvertisement("AA:BB:CC:DD:EE:FF", null, data)));
        }

        [Fact]
        public void Validates_codes_and_addresses()
        {
            Assert.Equal("1a2b", IFitScanner.NormalizeCode(" 1A2B "));
            Assert.Throws<ArgumentException>(() => IFitScanner.NormalizeCode("1a2g"));
            Assert.Equal(0x0ABBCCDDEEFFUL, BleAddress.Parse("0a:bb:cc:dd:ee:ff"));
            Assert.Equal("0A:BB:CC:DD:EE:FF", BleAddress.Format(0x0ABBCCDDEEFF));
            Assert.Throws<ArgumentException>(() => BleAddress.Parse("AA:BB:CC:DD:EE"));
        }

        [Fact]
        public void Formats_values_like_the_original()
        {
            Assert.Equal("5.0", ValueFormat.ToText(5.0));
            Assert.Equal("5.25", ValueFormat.ToText(5.25));
            Assert.Equal("2", ValueFormat.ToText(2L));
            Assert.Equal("         2.0", ValueFormat.ToColumn(2L));
            Assert.Equal("         N/A", ValueFormat.ToColumn(null));
            var json = ValueFormat.ToJson(new Dictionary<string, object> { ["Kph"] = 5.0, ["Pulse"] = new PulseReading(90, source: PulseSource.Hand) });
            Assert.Equal(
                "{\"Kph\":5.0,\"Pulse\":{\"pulse\":90,\"average\":0,\"count\":0,\"source\":1}}",
                json.Replace("\r\n", "").Replace(" ", ""));
        }

        [Theory]
        [InlineData("scan --timeout 0.5", 0)]
        [InlineData("--debug info AA:BB:CC:DD:EE:FF -v", 0)]
        [InlineData("set AA:BB:CC:DD:EE:FF 00 Kph=5.0 Incline=-1", 0)]
        [InlineData("relay AA:BB:CC:DD:EE:FF 00 --name X --interval 2", 0)]
        [InlineData("scan --timeout 0", 1)]
        [InlineData("activate AA:BB:CC:DD:EE:FF --max-attempts 0", 1)]
        [InlineData("activate AA:BB:CC:DD:EE:FF", 0)]
        public void Parses_command_lines(string commandLine, int errors) =>
            Assert.Equal(errors, Program.BuildCommandLine().Parse(commandLine.Split(' ')).Errors.Count);
    }
}
