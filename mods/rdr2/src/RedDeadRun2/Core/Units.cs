using System;
using System.Globalization;

namespace RedDeadRun2.Core;

public enum Units { Imperial, Metric }

public static class UnitText
{
    static double Unit(Units u) => u == Units.Imperial ? 1609.344 : 1000;

    public static string Speed(double mps, Units u) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.0} {1}", mps * 3600 / Unit(u), u == Units.Imperial ? "mph" : "km/h");

    public static string Distance(double metres, Units u) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}", metres / Unit(u), u == Units.Imperial ? "mi" : "km");

    public static string Pace(double mps, Units u)
    {
        string per = u == Units.Imperial ? "/mi" : "/km";
        return mps < 0.1 ? "-- " + per : Duration(Unit(u) / mps) + " " + per;
    }

    public static string Duration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : t.ToString(@"m\:ss");
    }
}
