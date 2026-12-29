using System.Linq;
using GTA;
using GTA.Native;

namespace GTRunIV;

/// The weather and the time of day.
public static class Sky
{
    static readonly (string Title, Weather? Kind)[] weathers =
    {
        ("The game's own", null), ("Extra sunny", Weather.ExtraSunny), ("Sunny", Weather.Sunny), ("Sunny and windy", Weather.SunnyAndWindy),
        ("Cloudy", Weather.Cloudy), ("Rain", Weather.Raining), ("Drizzle", Weather.Drizzle), ("Fog", Weather.Foggy), ("Thunderstorm", Weather.ThunderStorm),
    };

    /// What the menu shows. The first gives the weather back to the game.
    public static string[] Weathers => weathers.Select(w => w.Title).ToArray();

    /// The chosen one. It stays until another is chosen.
    public static string Current { get; private set; } = weathers[0].Title;

    public static void SetWeather(string title)
    {
        Current = title;
        if (weathers.First(w => w.Title == title).Kind is { } kind) Function.Call("FORCE_WEATHER_NOW", (int)kind);
        else Function.Call("RELEASE_WEATHER");
    }

    public static int Hour => World.CurrentDayTime.Hours;

    /// The clock runs on from there.
    public static void SetHour(int hour) => Function.Call("SET_TIME_OF_DAY", hour, 0);
}
