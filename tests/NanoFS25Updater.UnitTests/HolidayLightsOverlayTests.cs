namespace NanoFS25Updater.UnitTests;

public sealed class HolidayLightsOverlayTests
{
    [Fact]
    public void HolidayLightsOverlayDoesNotUseBitmapCache()
    {
        var source = File.ReadAllText(FindOverlay());
        Assert.DoesNotContain("CacheMode =", source);
        Assert.DoesNotContain("new BitmapCache", source);
        Assert.Contains("Brushes.Transparent", source);
        Assert.Contains("ClearLights", source);
        Assert.Contains("IsVisibleChanged", source);
    }

    [Fact]
    public void ToneBrushIsRegisteredInStylesBeforePagesMerge()
    {
        var styles = File.ReadAllText(FindAppFile("Styles.xaml"));
        var app = File.ReadAllText(FindAppFile("App.xaml"));
        Assert.Contains("x:Key=\"ToneBrush\"", styles);
        Assert.Contains("StatusToneBrushConverter", styles);
        Assert.DoesNotContain("ToneBrush", app);
        Assert.Contains("Source=\"Styles.xaml\"", app);
        Assert.Contains("Source=\"Pages.xaml\"", app);
        Assert.True(
            app.IndexOf("Styles.xaml", StringComparison.Ordinal) < app.IndexOf("Pages.xaml", StringComparison.Ordinal),
            "Styles.xaml must merge before Pages.xaml so ToneBrush is available to page templates.");
    }

    [Fact]
    public void StartupMilestonesAreLoggedFromShellAndViewModel()
    {
        var window = File.ReadAllText(FindAppFile("MainWindow.xaml.cs"));
        var viewModel = File.ReadAllText(FindAppFile("MainViewModel.cs"));
        var app = File.ReadAllText(FindAppFile("App.xaml.cs"));
        Assert.Contains("NoteStartup(\"DataContext assigned.\")", window);
        Assert.Contains("VerifyShellRendered", window);
        Assert.Contains("ContentRendered", window);
        Assert.Contains("ReportShellRenderFailure", window);
        Assert.Contains("Settings loaded.", viewModel);
        Assert.Contains("Startup completed.", viewModel);
        Assert.Contains("Dependency injection initialized.", app);
        Assert.Contains("Main window shown.", app);
    }

    private static string FindOverlay() => FindAppFile("HolidayLightsOverlay.cs");

    private static string FindAppFile(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NanoFS25Updater.App", name);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"{name} was not found above the test output directory.");
    }
}
