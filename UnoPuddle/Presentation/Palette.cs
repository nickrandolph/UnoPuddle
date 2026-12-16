using Microsoft.UI.Xaml.Data;

namespace UnoPuddle.Presentation;

/// <summary>The colours of a mood: the sky and what is written on it, the ground and what is written there.</summary>
public sealed class Palette
{
    public Brush? Sky { get; set; }
    public Brush? Ink { get; set; }
    public Brush? Ground { get; set; }
    public Brush? Text { get; set; }
    public Brush? Track { get; set; }
    public Brush? Bar { get; set; }
}

/// <summary>
/// Turns a <see cref="Mood"/> into one colour of its palette, named by the converter parameter.
/// The palettes themselves are written in XAML.
/// </summary>
public sealed class PaletteConverter : IValueConverter
{
    public Palette? Sunny { get; set; }
    public Palette? Night { get; set; }
    public Palette? Cloudy { get; set; }
    public Palette? Foggy { get; set; }
    public Palette? Rainy { get; set; }
    public Palette? Snowy { get; set; }
    public Palette? Stormy { get; set; }

    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        var palette = value switch
        {
            Mood.Sunny => Sunny,
            Mood.Night => Night,
            Mood.Foggy => Foggy,
            Mood.Rainy => Rainy,
            Mood.Snowy => Snowy,
            Mood.Stormy => Stormy,
            _ => Cloudy,
        };
        return (parameter as string) switch
        {
            "Sky" => palette?.Sky,
            "Ink" => palette?.Ink,
            "Ground" => palette?.Ground,
            "Track" => palette?.Track,
            "Bar" => palette?.Bar,
            _ => palette?.Text,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
