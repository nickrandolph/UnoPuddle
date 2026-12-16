using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace UnoPuddle.Presentation;

public sealed partial class MainPage : Page
{
    public MainPage()
    {
        this.InitializeComponent();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>Enter goes to the first suggestion, or to what was typed. Escape clears the box.</summary>
    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Enter:
                ViewModel?.SubmitCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape:
                ViewModel?.ClearQueryCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void OnSuggestionClick(object sender, RoutedEventArgs e) =>
        ViewModel?.PickCommand.Execute((sender as FrameworkElement)?.DataContext as Place);
}
