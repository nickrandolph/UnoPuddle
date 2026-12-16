using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace UnoPuddle.Presentation;

/// <summary>An hour of the forecast, ready to show. <see cref="Scene"/> is the mood the window is dressed in.</summary>
public record HourItem(string Label, Mood Mood, string Temperature, Mood Scene);

/// <summary>A day of the forecast, with its bar from low to high on the scale of all the days.</summary>
public record DayItem(string Label, Mood Mood, string Low, string High,
    GridLength Before, GridLength Span, GridLength After, Mood Scene);

/// <summary>The window: a sky with Puddle in it, and the forecast written in the ground.</summary>
public partial class MainViewModel : ObservableObject
{
    /// <summary>The city to open on, instead of Toronto. Set it before the application starts.</summary>
    public static string StartCity { get; set; } = HomeCity;

    private enum Stage { Pending, Ready, Failed }

    private readonly WeatherService _weather;
    private Target _target;
    private Stage _stage = Stage.Pending;
    private bool _found = true;
    private string _failure = "";
    private CancellationTokenSource? _loading;
    private CancellationTokenSource? _searching;

    private const string HomeCity = "Toronto";

    /// <summary>Where Toronto is, which saves looking it up at every start.</summary>
    private static readonly Place Home = new(HomeCity, 43.70643, -79.39864, "Canada", "Ontario");

    private static Target StartTarget => StartCity == HomeCity ? new Target.At(Home) : new Target.Search(StartCity);

    private static (Target Target, WeatherService Weather, Task<Report?> Report)? _early;

    /// <summary>
    /// Asks for the weather of <see cref="StartCity"/> before there is a window to show it in,
    /// so that the answer is on its way while the application starts.
    /// </summary>
    public static void AskEarly()
    {
        if (_early is null)
        {
            var weather = new WeatherService();
            var target = StartTarget;
            _early = (target, weather, weather.FetchReport(target));
        }
    }

    public MainViewModel() : this(_early?.Weather ?? new WeatherService())
    {
    }

    public MainViewModel(WeatherService weather)
    {
        _weather = weather;
        _target = _early?.Target ?? StartTarget;
        Console.WriteLine("puddle: started");
        _ = Load();
    }

    /// <summary>The last good answer stays on show while the next one loads, or if it fails.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReport), nameof(PlaceName), nameof(Region), nameof(Temperature), nameof(Summary))]
    private Report? _report;

    /// <summary>An outfit somebody is trying on, instead of the one for the weather.</summary>
    [ObservableProperty]
    private Mood? _trying;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitsLabel), nameof(Temperature), nameof(Summary))]
    private bool _fahrenheit;

    [ObservableProperty]
    private string _query = "";

    [ObservableProperty]
    private Mood _mood = Mood.Cloudy;

    [ObservableProperty]
    private string _says = "";

    [ObservableProperty]
    private bool _canRetry;

    [ObservableProperty]
    private bool _hasSuggestions;

    [ObservableProperty]
    private IReadOnlyList<HourItem> _hours = [];

    [ObservableProperty]
    private IReadOnlyList<DayItem> _days = [];

    public ObservableCollection<Place> Suggestions { get; } = [];

    public bool HasReport => Report is not null;
    public string PlaceName => Report?.Place.Name ?? "";
    public string Region => Report?.Place.Region ?? "";
    public string UnitsLabel => Fahrenheit ? "°F" : "°C";
    public string Temperature => Report is { } report ? Moods.Degrees(report.Celsius, Fahrenheit) : "";
    public string Summary => Report is { } report
        ? $"{report.Summary}, feels like {Moods.Degrees(report.FeelsLike, Fahrenheit)}"
        : "";

    private Mood WeatherMood => Report?.Mood ?? Mood.Cloudy;

    partial void OnFahrenheitChanged(bool value) => Refresh();

    partial void OnTryingChanged(Mood? value) => Refresh();

    partial void OnQueryChanged(string value) => _ = Search(value);

    [RelayCommand]
    private void ToggleUnits() => Fahrenheit = !Fahrenheit;

    /// <summary>Tapping Puddle tries on the next outfit in the wardrobe.</summary>
    [RelayCommand]
    private void NextOutfit()
    {
        var next = Mood.Next();
        Trying = next != WeatherMood ? next : null;
    }

    [RelayCommand]
    private Task Retry() => Load();

    [RelayCommand]
    private Task Pick(Place? place) => place is null ? Task.CompletedTask : Go(new Target.At(place));

    /// <summary>Enter: the first suggestion, or else whatever was typed.</summary>
    [RelayCommand]
    private Task Submit()
    {
        var name = Query.Trim();
        if (Suggestions.FirstOrDefault() is { } first)
        {
            return Go(new Target.At(first));
        }
        return name.Length > 0 ? Go(new Target.Search(name)) : Task.CompletedTask;
    }

    /// <summary>Escape.</summary>
    [RelayCommand]
    private void ClearQuery() => Query = "";

    private Task Go(Target target)
    {
        _target = target;
        Trying = null;
        Query = "";
        return Load();
    }

    private async Task Load()
    {
        _loading?.Cancel();
        var loading = _loading = new CancellationTokenSource();
        _stage = Stage.Pending;
        Refresh();
        try
        {
            // The first answer may have been asked for already.
            var early = _early;
            _early = null;
            var report = early is { } asked && ReferenceEquals(asked.Weather, _weather) && _target == asked.Target
                ? await asked.Report
                : await _weather.FetchReport(_target, loading.Token);
            if (loading.IsCancellationRequested)
            {
                return;
            }
            _stage = Stage.Ready;
            _found = report is not null;
            if (report is not null)
            {
                Report = report;
            }
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
            return;
        }
        catch (WeatherException failure)
        {
            if (loading.IsCancellationRequested)
            {
                return;
            }
            _stage = Stage.Failed;
            _failure = failure.Message;
        }
        Refresh();
    }

    /// <summary>Each keystroke replaces the search before it, so this waits for a pause in typing.</summary>
    private async Task Search(string query)
    {
        _searching?.Cancel();
        var searching = _searching = new CancellationTokenSource();
        SetSuggestions([]);
        var name = query.Trim();
        if (name.Length < 2)
        {
            return;
        }
        try
        {
            await Task.Delay(300, searching.Token);
            var places = await _weather.FindPlaces(name, searching.Token);
            if (!searching.IsCancellationRequested)
            {
                SetSuggestions(places);
            }
        }
        catch (Exception error) when (error is OperationCanceledException or WeatherException)
        {
            // No suggestions; Enter still searches for what was typed.
        }
    }

    private void SetSuggestions(IReadOnlyList<Place> places)
    {
        Suggestions.Clear();
        foreach (var place in places)
        {
            Suggestions.Add(place);
        }
        HasSuggestions = Suggestions.Count > 0;
    }

    /// <summary>Works out everything on show from the answer, the outfit and the units.</summary>
    private void Refresh()
    {
        Mood = Trying ?? WeatherMood;
        CanRetry = _stage == Stage.Failed;
        Says = (_stage, _target) switch
        {
            _ when Trying is not null => "Just trying this on. Tap me for the next one.",
            (Stage.Pending, _) => "Let me stick my head out and look…",
            (Stage.Failed, _) => _failure,
            (Stage.Ready, Target.Search search) when !_found => $"I can't find “{search.Name}”. Is that how it's spelled?",
            (Stage.Ready, _) when !_found => "",
            _ => Report is { } report ? Moods.Remark(report.Mood, report.Celsius) : "",
        };

        if (Report is not { } shown)
        {
            return;
        }
        Hours = [.. shown.Hours.Select(hour => new HourItem(hour.Label, hour.Mood, Moods.Degrees(hour.Celsius, Fahrenheit), Mood))];

        var coldest = shown.Days.Select(day => day.Low).DefaultIfEmpty(0).Min();
        var warmest = shown.Days.Select(day => day.High).DefaultIfEmpty(0).Max();
        var span = Math.Max(warmest - coldest, 1.0);
        Days =
        [
            .. shown.Days.Select(day => new DayItem(
                day.Label,
                day.Mood,
                Moods.Degrees(day.Low, Fahrenheit),
                Moods.Degrees(day.High, Fahrenheit),
                Star(day.Low - coldest),
                Star(Math.Max(day.High - day.Low, span * 0.06)),
                Star(warmest - day.High),
                Mood)),
        ];
    }

    private static GridLength Star(double value) => new(Math.Max(value, 0), GridUnitType.Star);

    partial void OnReportChanged(Report? value)
    {
        Refresh();
        Console.WriteLine($"puddle: weather shown for {value?.Place.Name}");
    }

    // Lines like these, as the original prints, also let a script time the start and find an outfit.
    partial void OnMoodChanged(Mood value) => Console.WriteLine($"puddle: dressed for {value}");
}
