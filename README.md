# Puddle, on Uno Platform

A small weather app with a raindrop who dresses for it. This is [Puddle](https://github.com/matttanguayuno/puddle), which was written in Rust with FerroUI, recreated with [Uno Platform](https://platform.uno): one C# and XAML codebase for Windows, macOS, Linux, the browser, Android, iOS and tvOS. The weather comes from [Open-Meteo](https://open-meteo.com), which needs no key.

**Try it:** https://nickrandolph.github.io/UnoPuddle/ (add `?city=Lisbon` to open on another city).

| Folder | What it holds |
|---|---|
| `UnoPuddle/Presentation/MainPage.xaml` | The window: the search box, the scene, the forecast |
| `UnoPuddle/Presentation/Scenes/` | Puddle and the sky, one XAML scene for each kind of weather, animated with storyboards |
| `UnoPuddle/Presentation/Styles/Puddle.xaml` | The font, the colours of each mood, the small weather symbols, the control styles |
| `UnoPuddle/Presentation/MainViewModel.cs` | What is on show: the place, the outfit, the units, the search |
| `UnoPuddle/Services/WeatherService.cs`, `UnoPuddle/Models/Weather.cs` | The weather, and what Puddle makes of it |
| `UnoPuddle.Tests/` | Tests of the weather logic |

The interface is all XAML. Nothing is drawn in C#.

## Run it

You need the .NET 10 SDK. [`uno-check`](https://platform.uno/docs/articles/external/uno.check/doc/using-uno-check.html) installs the rest.

```sh
dotnet run --project UnoPuddle -f net10.0-desktop                # Toronto
dotnet run --project UnoPuddle -f net10.0-desktop -- "Lisbon"    # anywhere else
dotnet run --project UnoPuddle -f net10.0-desktop -- --check     # print the live weather, with no window
dotnet test UnoPuddle.Tests
```

To build a single platform without the workloads of the others, add `-p:TargetFrameworksOverride=net10.0-desktop` (or `net10.0-browserwasm`, and so on).

## The website

GitHub builds the WebAssembly app and publishes it to GitHub Pages on every push to `main` (`.github/workflows/pages.yml`).

## Work offline

`python3 dev/mock_api.py` from the original repository stands in for Open-Meteo, with made-up weather of every kind. Start Puddle with `PUDDLE_API=http://127.0.0.1:8787`.

## Let an agent drive it

`.mcp.json` registers the Uno Platform docs server and the Uno App server, which lets an agent start the app, read the interface, click, type, take screenshots and check Hot Reload.

## Credits

The design, the drawings and the words are from [Puddle](https://github.com/matttanguayuno/puddle) (MIT). The font is Baloo 2 (SIL Open Font License, `UnoPuddle/Assets/Fonts/Baloo2-OFL.txt`).
