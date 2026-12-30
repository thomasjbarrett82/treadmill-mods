using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace RedDeadRun2.Core;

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

    /// How the bridge is getting on with the treadmill, such as "connecting". Older bridges do not say.
    [DataMember(Name = "status")] public string? Status { get; private set; }

    /// The walk so far, or null while the bridge has none.
    [DataMember(Name = "session_m")] public double? SessionM { get; private set; }
    [DataMember(Name = "session_s")] public double? SessionS { get; private set; }
    [DataMember(Name = "slope_pct")] public double SlopePct { get; private set; }
    /// The incline that practice mode would have set.
    [DataMember(Name = "practice_pct")] public double? PracticePct { get; private set; }
    /// Something to tell the player. Repeated for a few seconds.
    [DataMember(Name = "notice")] public string? Notice { get; private set; }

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
