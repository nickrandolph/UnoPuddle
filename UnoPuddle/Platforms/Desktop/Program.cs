using Uno.UI.Hosting;

namespace UnoPuddle;

internal class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Print the live weather, with no window: UnoPuddle --check "Lisbon"
        if (args.Contains("--check"))
        {
            var city = args.FirstOrDefault(arg => !arg.StartsWith("--")) ?? "Toronto";
            return new Services.WeatherService().Check(city).GetAwaiter().GetResult();
        }

        var host = UnoPlatformHostBuilder.Create()
            .App(() => new App())
            .UseX11()
            .UseLinuxFrameBuffer()
            .UseMacOS()
            .UseWin32()
            .Build();

        host.Run();
        return 0;
    }
}
