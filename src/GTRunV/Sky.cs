using System;
using GTA;
using GTA.Native;

namespace GTRunV;

/// The weather and the time of day. Both are set once and then run on as usual.
public static class Sky
{
    /// What the menu shows, and the game's own kinds.
    public static readonly (string Title, Weather Kind)[] Weathers =
    {
        ("Extra sunny", Weather.ExtraSunny), ("Clear", Weather.Clear), ("Cloudy", Weather.Clouds), ("Smog", Weather.Smog),
        ("Fog", Weather.Foggy), ("Overcast", Weather.Overcast), ("Rain", Weather.Raining), ("Thunderstorm", Weather.ThunderStorm),
        ("Clearing up", Weather.Clearing), ("Light snow", Weather.Snowlight), ("Snow", Weather.Snowing), ("Blizzard", Weather.Blizzard),
        ("Christmas snow", Weather.Christmas), ("Halloween", Weather.Halloween),
    };

    /// Where the current weather is in the list, or -1.
    public static int WeatherIndex
    {
        get
        {
            var now = World.Weather;
            return Array.FindIndex(Weathers, w => w.Kind == now);
        }
    }

    /// Not held: the game changes it again when it next would.
    public static void SetWeather(int index) => World.Weather = Weathers[index].Kind;

    public static int Hour => Function.Call<int>(Hash.GET_CLOCK_HOURS);

    public static void SetHour(int hour) => Function.Call(Hash.SET_CLOCK_TIME, hour, 0, 0);
}
