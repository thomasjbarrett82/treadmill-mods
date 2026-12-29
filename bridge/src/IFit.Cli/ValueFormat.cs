using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using IFit.Protocol;
using Newtonsoft.Json;

namespace IFit.Cli
{
    /// <summary>Converts characteristic values to and from text.</summary>
    internal static class ValueFormat
    {
        public static string ToText(object value)
        {
            switch (value)
            {
                case double number:
                    var text = number.ToString(CultureInfo.InvariantCulture);
                    return Math.Floor(number) == number && !text.Contains("E") ? text + ".0" : text;
                case byte[] data:
                    return ToHex(data);
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            }
        }

        public static string ToColumn(object? value)
        {
            switch (value)
            {
                case null:
                    return "N/A".PadLeft(12);
                case bool _:
                    return ToText(value).PadLeft(12);
                case double _:
                case long _:
                    return Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("F1", CultureInfo.InvariantCulture).PadLeft(12);
                case PulseReading reading:
                    return reading.Pulse.ToString(CultureInfo.InvariantCulture).PadLeft(12);
                default:
                    var text = ToText(value);
                    return text.Substring(0, Math.Min(12, text.Length)).PadLeft(12);
            }
        }

        public static string ToJson(IReadOnlyDictionary<string, object> values) =>
            JsonConvert.SerializeObject(values.ToDictionary(v => v.Key, v => ToJsonValue(v.Value)), Formatting.Indented);

        /// <summary>Parses the value of a KEY=VALUE pair: a number if possible, or else text.</summary>
        public static object Parse(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : (object)text;

        private static object ToJsonValue(object value)
        {
            switch (value)
            {
                case PulseReading reading:
                    return new { pulse = reading.Pulse, average = reading.Average, count = reading.Count, source = (int)reading.Source };
                case byte[] data:
                    return ToHex(data);
                default:
                    return value;
            }
        }

        private static string ToHex(byte[] data) => Convert.ToHexStringLower(data);
    }
}
