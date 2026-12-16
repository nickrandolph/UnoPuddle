using UnoPuddle.Services;

namespace UnoPuddle.Tests;

public class WeatherTests
{
    [Test]
    public void CodesBecomeMoods()
    {
        Moods.FromCode(0, true).Should().Be(Mood.Sunny);
        Moods.FromCode(0, false).Should().Be(Mood.Night);
        Moods.FromCode(81, false).Should().Be(Mood.Rainy);
        Moods.FromCode(86, true).Should().Be(Mood.Snowy);
        Moods.FromCode(95, true).Should().Be(Mood.Stormy);
        Moods.FromCode(3, true).Should().Be(Mood.Cloudy);
        Moods.FromCode(48, true).Should().Be(Mood.Foggy);
    }

    [Test]
    public void TheWardrobeGoesRound()
    {
        var mood = Mood.Sunny;
        foreach (var _ in Moods.All)
        {
            mood = mood.Next();
        }
        mood.Should().Be(Mood.Sunny);
    }

    [Test]
    public void Labels()
    {
        Moods.Weekday("2026-12-15").Should().Be("Tue");
        Moods.Weekday("2028-02-29").Should().Be("Tue");
        Moods.HourLabel("2026-12-15T00:00").Should().Be("12 am");
        Moods.HourLabel("2026-12-15T15:00").Should().Be("3 pm");
        Moods.Degrees(-0.4, false).Should().Be("0°");
        Moods.Degrees(-5.0, false).Should().Be("−5°");
        Moods.Degrees(20.0, true).Should().Be("68°");
    }

    [Test]
    public void MissingReadingsAreLeftOut()
    {
        var forecast = WeatherService.ParseForecast(
            """
            {"current":{"time":"2026-12-15T15:15","interval":900,"temperature_2m":-3,"apparent_temperature":-7.5,"is_day":1,"weather_code":73},
             "hourly":{"time":["2026-12-15T15:00","2026-12-15T16:00","2026-12-15T17:00"],"temperature_2m":[-2,null,-4.5],
                       "weather_code":[73,73,3],"is_day":[1,1,0]},
             "daily":{"time":["2026-12-15","2026-12-16"],"weather_code":[73,null],
                      "temperature_2m_max":[-1,2],"temperature_2m_min":[-8,-3]}}
            """);
        var place = new Place("Toronto", 43.7, -79.4, "Canada", "");
        var report = WeatherService.BuildReport(place, forecast);

        report.Place.Region.Should().Be("Canada");
        report.Hours.Select(hour => hour.Label).Should().Equal("Now", "5 pm");
        report.Hours[0].Celsius.Should().Be(report.Celsius);
        report.Days.Should().HaveCount(1);
        report.Days[0].Label.Should().Be("Today");
        report.Mood.Should().Be(Mood.Snowy);
        report.Summary.Should().Be("Snow");
    }

    [Test]
    public void NoMatchHasNoResultsField()
    {
        var places = WeatherService.ParsePlaces("""{"generationtime_ms":0.4}""");
        (places.Results ?? []).Should().BeEmpty();
    }

    [Test]
    public void Remarks()
    {
        Moods.Remark(Mood.Sunny, 31).Should().Be("I am evaporating. Find me some shade.");
        Moods.Remark(Mood.Cloudy, 2).Should().Be("Two hands on the mug kind of day.");
        Moods.Remark(Mood.Stormy, 10).Should().Be("I live in this blanket now.");
    }
}
