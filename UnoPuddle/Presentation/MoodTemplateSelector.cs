namespace UnoPuddle.Presentation;

/// <summary>Picks the XAML template of a <see cref="Mood"/>: a scene, or a small symbol.</summary>
public sealed class MoodTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Sunny { get; set; }
    public DataTemplate? Night { get; set; }
    public DataTemplate? Cloudy { get; set; }
    public DataTemplate? Foggy { get; set; }
    public DataTemplate? Rainy { get; set; }
    public DataTemplate? Snowy { get; set; }
    public DataTemplate? Stormy { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        Mood.Sunny => Sunny,
        Mood.Night => Night,
        Mood.Foggy => Foggy,
        Mood.Rainy => Rainy,
        Mood.Snowy => Snowy,
        Mood.Stormy => Stormy,
        _ => Cloudy,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
