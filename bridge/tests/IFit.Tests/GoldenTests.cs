using System.Collections.Generic;
using System.IO;
using System.Linq;
using IFit.Ftms;
using IFit.Protocol;
using Newtonsoft.Json.Linq;
using Xunit;

namespace IFit.Tests
{
    /// <summary>Compares the port with recorded output of the original ianchi/ifit, except the target incline, which it sends in degrees.</summary>
    public class GoldenTests
    {
        private static readonly JObject Golden = Load();

        private static JObject Load()
        {
            using (var reader = new StreamReader(typeof(GoldenTests).Assembly.GetManifestResourceStream("golden.json")!))
                return JObject.Parse(reader.ReadToEnd());
        }

        [Fact]
        public void Characteristics_match()
        {
            Assert.Equal(Golden["characteristics"]!.Count(), Characteristics.All.Count);
            var ones = Enumerable.Repeat((byte)1, 45).ToArray();
            foreach (var expected in Golden["characteristics"]!)
            {
                var actual = Characteristics.ByName[(string)expected["name"]!];
                Assert.Equal((int)expected["id"]!, actual.Id);
                Assert.Equal((bool)expected["readOnly"]!, actual.ReadOnly);
                Assert.Equal((int)expected["size"]!, actual.Converter!.Size);

                var decoded = actual.Converter.Decode(ones, 0);
                if (decoded is PulseReading pulse)
                    Assert.Equal((int)expected["decoded"]!["pulse"]!, pulse.Pulse);
                else
                    Assert.Equal(((JValue)expected["decoded"]!).Value, decoded);
            }
        }

        [Fact]
        public void Requests_and_messages_match()
        {
            foreach (var item in Golden["requests"]!)
            {
                var request = IFitProtocol.BuildRequest(
                    (SportsEquipment)(int)item["equipment"]!, (Command)(int)item["command"]!, Hex.Decode((string)item["payload"]!));
                Assert.Equal((string)item["request"]!, Hex.Encode(request));
                Assert.Equal(item["messages"]!.Select(m => (string)m!), MessageFraming.Split(request).Select(Hex.Encode));
            }
        }

        [Fact]
        public void Write_and_read_payloads_match()
        {
            var equipment = new EquipmentInformation(SportsEquipment.Treadmill, Characteristics.ById);
            foreach (var item in Golden["payloads"]!)
            {
                var writes = ((JObject)item["writes"]!).Properties()
                    .Select(w => new WriteValue(Characteristics.ByName[w.Name], ((JValue)w.Value).Value!));
                var reads = item["reads"]!.Select(r => Characteristics.ByName[(string)r!]);
                Assert.Equal((string)item["payload"]!, Hex.Encode(IFitProtocol.BuildWriteAndReadPayload(equipment, writes, reads)));
            }
        }

        [Fact]
        public void Ftms_values_match()
        {
            foreach (var item in Golden["treadmill"]!)
            {
                Assert.Equal((string)item["value"]!, Hex.Encode(FtmsEncoding.TreadmillData(
                    (double?)item["speed"], (double?)item["incline"], (double?)item["distance"], (int?)item["heartRate"])));
            }

            foreach (var item in Golden["targets"]!)
            {
                Assert.Equal((string)item["speed"]!, Hex.Encode(FtmsEncoding.StatusTargetSpeedChanged((double)item["value"]!)));
                Assert.Equal((string)item["incline"]!, Hex.Encode(FtmsEncoding.StatusTargetInclineChanged((double)item["value"]!)));
            }

            foreach (var item in Golden["ranges"]!)
            {
                var v = item["values"]!.Select(x => (double)x).ToArray();
                var ranges = new FtmsRanges(v[0], v[1], v[2], v[3], v[4], v[5]);
                Assert.Equal((string)item["speed"]!, Hex.Encode(FtmsEncoding.SupportedSpeedRange(ranges)));
                Assert.Equal((string)item["incline"]!, Hex.Encode(FtmsEncoding.SupportedInclineRange(ranges)));
            }

            Assert.Equal((string)Golden["feature"]!, Hex.Encode(FtmsEncoding.FitnessMachineFeature(heartRate: false)));
            Assert.Equal((string)Golden["featureAll"]!, Hex.Encode(FtmsEncoding.FitnessMachineFeature()));
        }
    }
}
