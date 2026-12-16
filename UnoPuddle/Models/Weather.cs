using System.Text.Json.Serialization;

namespace UnoPuddle.Models;

/// <summary>What the sky is doing, which is also what Puddle wears.</summary>
public enum Mood
{
    Sunny,
    Night,
    Cloudy,
    Foggy,
    Rainy,
    Snowy,
    Stormy,
}

public static class Moods
{
    /// <summary>The order of the wardrobe.</summary>
    public static readonly Mood[] All =
        [Mood.Sunny, Mood.Cloudy, Mood.Rainy, Mood.Stormy, Mood.Snowy, Mood.Foggy, Mood.Night];

    /// <summary>The mood of a WMO weather code, as Open-Meteo reports them.</summary>
    public static Mood FromCode(int code, bool isDay) => code switch
    {
        0 or 1 when isDay => Mood.Sunny,
        0 or 1 => Mood.Night,
        45 or 48 => Mood.Foggy,
        >= 51 and <= 67 or >= 80 and <= 82 => Mood.Rainy,
        >= 71 and <= 77 or 85 or 86 => Mood.Snowy,
        >= 95 and <= 99 => Mood.Stormy,
        _ => Mood.Cloudy,
    };

    /// <summary>The next outfit in the wardrobe.</summary>
    public static Mood Next(this Mood mood)
    {
        var at = Array.IndexOf(All, mood);
        return All[(Math.Max(at, 0) + 1) % All.Length];
    }

    /// <summary>A WMO weather code in words.</summary>
    public static string Describe(int code) => code switch
    {
        0 => "Clear",
        1 => "Mostly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        >= 51 and <= 55 => "Drizzle",
        56 or 57 or 66 or 67 => "Freezing rain",
        61 => "Light rain",
        63 => "Rain",
        65 => "Heavy rain",
        71 => "Light snow",
        73 => "Snow",
        75 => "Heavy snow",
        77 => "Snow grains",
        >= 80 and <= 82 => "Showers",
        85 or 86 => "Snow showers",
        95 or 97 => "Thunderstorm",
        96 or 99 => "Thunder and hail",
        _ => "Cloudy",
    };

    /// <summary>What Puddle has to say about it.</summary>
    public static string Remark(Mood mood, double celsius) => mood switch
    {
        Mood.Sunny when celsius >= 30.0 => "I am evaporating. Find me some shade.",
        Mood.Sunny when celsius <= 0.0 => "Bright and freezing. The sun is a liar.",
        Mood.Sunny => "Shades on. No further questions.",
        Mood.Night => "Shh. The moon has this one covered.",
        Mood.Cloudy when celsius <= 5.0 => "Two hands on the mug kind of day.",
        Mood.Cloudy => "That one up there is my cousin.",
        Mood.Foggy => "I had a whole view here a minute ago.",
        Mood.Rainy => "Family reunion! Bring an umbrella.",
        Mood.Snowy => "Catch one on your tongue. I'll wait.",
        _ => "I live in this blanket now.",
    };

    /// <summary>A temperature in whole degrees, with a true minus sign.</summary>
    public static string Degrees(double celsius, bool fahrenheit)
    {
        var value = fahrenheit ? celsius * 9.0 / 5.0 + 32.0 : celsius;
        // Rounds half away from zero, as Rust's f64::round does.
        var rounded = (long)Math.Round(value, MidpointRounding.AwayFromZero);
        return rounded < 0 ? $"−{-rounded}°" : $"{rounded}°";
    }

    /// <summary><c>2026-12-15T15:00</c> as <c>3 pm</c>.</summary>
    public static string HourLabel(string time)
    {
        var hour = time.Length >= 13 && int.TryParse(time.AsSpan(11, 2), out var parsed) ? parsed : 0;
        var twelve = hour % 12 == 0 ? 12 : hour % 12;
        return $"{twelve} {(hour < 12 ? "am" : "pm")}";
    }

    /// <summary>The day of the week of <c>2026-12-15</c>.</summary>
    public static string Weekday(string date)
    {
        string[] names = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
        return DateOnly.TryParseExact(date, "yyyy-MM-dd", out var day) ? names[(int)day.DayOfWeek] : names[0];
    }
}

public record Place(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("latitude")] double Latitude,
    [property: JsonPropertyName("longitude")] double Longitude,
    [property: JsonPropertyName("country")] string? Country = null,
    [property: JsonPropertyName("admin1")] string? Admin1 = null)
{
    /// <summary>The region and country, which tell one Springfield from another.</summary>
    public string Region => string.Join(", ",
        new[] { Admin1, Country }.Where(part => !string.IsNullOrEmpty(part) && part != Name));
}

public record Hour(string Label, Mood Mood, double Celsius);

public record Day(string Label, Mood Mood, double Low, double High);

public record Report(Place Place, Mood Mood, string Summary, double Celsius, double FeelsLike,
    IReadOnlyList<Hour> Hours, IReadOnlyList<Day> Days);

/// <summary>What to show the weather of: what somebody typed, or a place they picked.</summary>
public abstract record Target
{
    public sealed record Search(string Name) : Target;
    public sealed record At(Place Place) : Target;
}
