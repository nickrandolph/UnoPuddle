using Uno.Resizetizer;

namespace UnoPuddle;

public partial class App : Application
{
    /// <summary>
    /// Initializes the singleton application object. This is the first line of authored code
    /// executed, and as such is the logical equivalent of main() or WinMain().
    /// </summary>
    public App()
    {
        this.InitializeComponent();
    }

    protected Window? MainWindow { get; private set; }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        UseStartCity(args.Arguments);
        MainViewModel.AskEarly();

        MainWindow = new Window { Title = "Puddle" };
#if DEBUG
        MainWindow.UseStudio();
#endif
#if DESKTOP
        // The size of the original's window: 420 by 740, and no smaller than 340 by 480.
        MainWindow.AppWindow.Resize(new Windows.Graphics.SizeInt32(420, 740));
        if (MainWindow.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 340;
            presenter.PreferredMinimumHeight = 480;
        }
#endif
        // One page is the whole app, so there is no frame and nothing to navigate.
        MainWindow.Content = new MainPage();
        MainWindow.SetWindowIcon();
        MainWindow.Activate();
    }

    /// <summary>
    /// The city to open on, instead of Toronto: the first argument on a desktop (<c>UnoPuddle "Lisbon"</c>),
    /// or <c>?city=Lisbon</c> in the address of the web page.
    /// </summary>
    internal static void UseStartCity(string? arguments)
    {
        string? city = null;
        if (OperatingSystem.IsBrowser())
        {
            var query = (arguments ?? "").TrimStart('?');
            city = query.Split('&')
                .Select(pair => pair.Split('=', 2))
                .Where(pair => pair.Length == 2 && pair[0] == "city")
                .Select(pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')))
                .FirstOrDefault();
        }
        else if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS() && !OperatingSystem.IsTvOS())
        {
            city = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(arg => !arg.StartsWith("--"));
        }
        if (!string.IsNullOrWhiteSpace(city))
        {
            MainViewModel.StartCity = city;
        }
    }
}
