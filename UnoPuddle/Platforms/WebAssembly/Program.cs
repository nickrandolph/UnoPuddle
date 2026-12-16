using Uno.UI.Hosting;

namespace UnoPuddle;

public class Program
{
    public static async Task Main(string[] args)
    {
        // Ask for the weather first: the answer travels while the application is put together.
        using (var location = System.Runtime.InteropServices.JavaScript.JSHost.GlobalThis.GetPropertyAsJSObject("location"))
        {
            App.UseStartCity(location?.GetPropertyAsString("search"));
        }
        MainViewModel.AskEarly();

        var host = UnoPlatformHostBuilder.Create()
            .App(() => new App())
            .UseWebAssembly()
            .Build();

        await host.RunAsync();
    }
}