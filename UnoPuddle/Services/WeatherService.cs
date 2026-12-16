using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnoPuddle.Services;

/// <summary>A failure to show as it is: what Puddle says when the weather can't be had.</summary>
public sealed class WeatherException(string message) : Exception(message);

/// <summary>
/// The weather, from Open-Meteo (https://open-meteo.com): no key, no account.
/// <c>PUDDLE_API</c> sends both requests to another server, such as <c>dev/mock_api.py</c>.
/// </summary>
public class WeatherService(HttpClient http)
{
    public const string Offline = "I can't reach the weather service. Is the internet on?";

    public WeatherService() : this(new HttpClient { Timeout = TimeSpan.FromSeconds(12) })
    {
    }

    public static string Endpoint(string defaultBase, string path)
    {
        var custom = Environment.GetEnvironmentVariable("PUDDLE_API");
        return string.IsNullOrEmpty(custom) ? defaultBase + path : custom.TrimEnd('/') + path;
    }

    private async Task<T> Get<T>(string url, (string Name, string Value)[] query, CancellationToken ct)
    {
        var address = url + "?" + string.Join("&",
            query.Select(pair => $"{Uri.EscapeDataString(pair.Name)}={Uri.EscapeDataString(pair.Value)}"));
        string body;
        try
        {
            using var response = await http.GetAsync(address, ct);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                Console.Error.WriteLine($"puddle: the server answered {(int)response.StatusCode}");
                throw new WeatherException(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "The weather service is busy. Give it a minute."
                    : "The weather service had a problem. Give it a minute.");
            }
            body = await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            Console.Error.WriteLine($"puddle: {error.Message}");
            throw new WeatherException(Offline);
        }

        try
        {
            return (T)JsonSerializer.Deserialize(body, typeof(T), OpenMeteoJson.Default)!
                ?? throw new JsonException("empty answer");
        }
        catch (JsonException error)
        {
            Console.Error.WriteLine($"puddle: unexpected answer: {error.Message}");
            throw new WeatherException("The weather service sent something I can't read.");
        }
    }

    /// <summary>Places whose name starts like <paramref name="name"/>.</summary>
    public async Task<IReadOnlyList<Place>> FindPlaces(string name, CancellationToken ct = default)
    {
        var places = await Get<PlacesAnswer>(Endpoint("https://geocoding-api.open-meteo.com", "/v1/search"),
            [("name", name), ("count", "5"), ("language", "en"), ("format", "json")], ct);
        return places.Results ?? [];
    }

    /// <summary>The weather at <paramref name="target"/>, or null when there is no place of that name.</summary>
    public async Task<Report?> FetchReport(Target target, CancellationToken ct = default)
    {
        Place? place = target switch
        {
            Target.At at => at.Place,
            Target.Search search => (await FindPlaces(search.Name, ct)).FirstOrDefault(),
            _ => null,
        };
        if (place is null)
        {
            return null;
        }
        var forecast = await Get<ForecastAnswer>(Endpoint("https://api.open-meteo.com", "/v1/forecast"),
        [
            ("latitude", place.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("longitude", place.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("current", "temperature_2m,apparent_temperature,is_day,weather_code"),
            ("hourly", "temperature_2m,weather_code,is_day"),
            ("daily", "weather_code,temperature_2m_max,temperature_2m_min"),
            ("timezone", "auto"),
            ("forecast_days", "5"),
            ("forecast_hours", "7"),
        ], ct);
        return BuildReport(place, forecast);
    }

    /// <summary>Reads a forecast as Open-Meteo sends it.</summary>
    public static ForecastAnswer ParseForecast(string json) =>
        (ForecastAnswer)JsonSerializer.Deserialize(json, typeof(ForecastAnswer), OpenMeteoJson.Default)!;

    public static PlacesAnswer ParsePlaces(string json) =>
        (PlacesAnswer)JsonSerializer.Deserialize(json, typeof(PlacesAnswer), OpenMeteoJson.Default)!;

    public static Report BuildReport(Place place, ForecastAnswer forecast)
    {
        var current = forecast.Current;
        var code = (int)current.WeatherCode;
        var mood = Moods.FromCode(code, current.IsDay == 1.0);
        var thisHour = Prefix(current.Time, 13);

        var hours = new List<Hour>();
        var hourly = forecast.Hourly;
        for (var i = 0; i < hourly.Time.Count; i++)
        {
            var time = hourly.Time[i];
            // The measurement of this moment, not the forecast of the hour, so that the two agree.
            if (Prefix(time, 13) == thisHour)
            {
                hours.Add(new Hour("Now", mood, current.Temperature));
                continue;
            }
            if (At(hourly.Temperature, i) is { } celsius && At(hourly.WeatherCode, i) is { } hourCode && At(hourly.IsDay, i) is { } isDay)
            {
                hours.Add(new Hour(Moods.HourLabel(time), Moods.FromCode((int)hourCode, isDay == 1.0), celsius));
            }
        }

        var today = Prefix(current.Time, 10);
        var days = new List<Day>();
        var daily = forecast.Daily;
        for (var i = 0; i < daily.Time.Count; i++)
        {
            var date = daily.Time[i];
            if (At(daily.WeatherCode, i) is { } dayCode && At(daily.Low, i) is { } low && At(daily.High, i) is { } high)
            {
                days.Add(new Day(date == today ? "Today" : Moods.Weekday(date), Moods.FromCode((int)dayCode, true), low, high));
            }
        }

        return new Report(place, mood, Moods.Describe(code), current.Temperature, current.ApparentTemperature, hours, days);
    }

    private static string? Prefix(string text, int length) => text.Length >= length ? text[..length] : null;

    private static double? At(IReadOnlyList<double?> values, int index) => index < values.Count ? values[index] : null;

    /// <summary>Fetches the weather of <paramref name="city"/> and prints it, with no window: <c>--check</c>.</summary>
    public async Task<int> Check(string city)
    {
        Console.WriteLine($"Asking {Endpoint("https://api.open-meteo.com", "")}");
        try
        {
            var report = await FetchReport(new Target.Search(city));
            if (report is null)
            {
                Console.Error.WriteLine($"No place called {city}.");
                return 1;
            }
            Console.WriteLine($"{report.Place.Name}, {report.Place.Region}: {Moods.Degrees(report.Celsius, false)} and {report.Summary}");
            foreach (var day in report.Days)
            {
                Console.WriteLine($"  {day.Label,-6}{Moods.Degrees(day.Low, false),5} to {Moods.Degrees(day.High, false)}");
            }
            Console.WriteLine($"{report.Hours.Count} hours and {report.Days.Count} days read.");
            return 0;
        }
        catch (WeatherException error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}

public record PlacesAnswer([property: JsonPropertyName("results")] List<Place>? Results);

public record ForecastAnswer(
    [property: JsonPropertyName("current")] CurrentAnswer Current,
    [property: JsonPropertyName("hourly")] HourlyAnswer Hourly,
    [property: JsonPropertyName("daily")] DailyAnswer Daily);

public record CurrentAnswer(
    [property: JsonPropertyName("time")] string Time,
    [property: JsonPropertyName("temperature_2m")] double Temperature,
    [property: JsonPropertyName("apparent_temperature")] double ApparentTemperature,
    [property: JsonPropertyName("is_day")] double IsDay,
    [property: JsonPropertyName("weather_code")] double WeatherCode);

// A reading a weather model does not have is null; that hour or day is left out.
public record HourlyAnswer(
    [property: JsonPropertyName("time")] List<string> Time,
    [property: JsonPropertyName("temperature_2m")] List<double?> Temperature,
    [property: JsonPropertyName("weather_code")] List<double?> WeatherCode,
    [property: JsonPropertyName("is_day")] List<double?> IsDay);

public record DailyAnswer(
    [property: JsonPropertyName("time")] List<string> Time,
    [property: JsonPropertyName("weather_code")] List<double?> WeatherCode,
    [property: JsonPropertyName("temperature_2m_max")] List<double?> High,
    [property: JsonPropertyName("temperature_2m_min")] List<double?> Low);

[JsonSerializable(typeof(PlacesAnswer))]
[JsonSerializable(typeof(ForecastAnswer))]
[JsonSerializable(typeof(Place))]
public partial class OpenMeteoJson : JsonSerializerContext;
