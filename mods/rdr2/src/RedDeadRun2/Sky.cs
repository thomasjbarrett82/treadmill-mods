using System.Linq;
using RDR2;
using RDR2.Native;

namespace RedDeadRun2;

/// The weather and the time of day.
public static class Sky
{
    static readonly (string Title, WeatherType? Kind)[] weathers =
    {
        ("The game's own", null), ("Sunny", WeatherType.Sunny), ("Clear", WeatherType.HighPressure), ("Clearing up", WeatherType.Clearing),
        ("Misty", WeatherType.Misty), ("Fog", WeatherType.Fog), ("Overcast", WeatherType.Overcast), ("Dark clouds", WeatherType.OvercastDark),
        ("Drizzle", WeatherType.Drizzle), ("Shower", WeatherType.Shower), ("Rain", WeatherType.Rain), ("Thunder", WeatherType.Thunder),
        ("Thunderstorm", WeatherType.Thunderstorm), ("Sandstorm", WeatherType.Sandstorm), ("Light snow", WeatherType.Snowlight),
        ("Snow", WeatherType.Snow), ("Blizzard", WeatherType.Blizzard),
    };

    /// What the menu shows. The first gives the weather back to the game.
    public static string[] Weathers => weathers.Select(w => w.Title).ToArray();

    /// The chosen one. It stays until another is chosen.
    public static string Current { get; private set; } = weathers[0].Title;

    public static void SetWeather(string title)
    {
        Current = title;
        if (weathers.First(w => w.Title == title).Kind is { } kind) MISC._SET_OVERRIDE_WEATHER((uint)kind);
        else MISC.CLEAR_OVERRIDE_WEATHER();
    }

    /// When the script ends, or nothing could change the weather any more.
    public static void GiveBack()
    {
        if (Current != weathers[0].Title) SetWeather(weathers[0].Title);
    }

    public static int Hour => CLOCK.GET_CLOCK_HOURS();

    /// The clock runs on from there.
    public static void SetHour(int hour) => CLOCK.SET_CLOCK_TIME(hour, 0, 0);
}
