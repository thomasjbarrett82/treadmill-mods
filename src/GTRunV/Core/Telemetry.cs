using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace GTRunV.Core;

/// One line from the bridge.
[DataContract]
public sealed class Telemetry
{
    static readonly DataContractJsonSerializer Json = new(typeof(Telemetry));

    [DataMember(Name = "speed_mps", IsRequired = true)] public double SpeedMps { get; private set; }
    [DataMember(Name = "stale", IsRequired = true)] public bool Stale { get; private set; }
    [DataMember(Name = "distance_m")] public double? DistanceM { get; private set; }
    [DataMember(Name = "incline_pct")] public double? InclinePct { get; private set; }

    /// The bridge will accept incline requests.
    [DataMember(Name = "can_incline")] public bool CanIncline { get; private set; }

    /// Null if the line is damaged or makes no sense.
    public static Telemetry? Parse(string line)
    {
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(line));
            var result = (Telemetry?)Json.ReadObject(stream);
            return result != null && result.SpeedMps >= 0 && result.SpeedMps < 15 ? result : null;
        }
        catch (Exception e) when (e is SerializationException or FormatException or OverflowException)
        {
            return null;
        }
    }
}
