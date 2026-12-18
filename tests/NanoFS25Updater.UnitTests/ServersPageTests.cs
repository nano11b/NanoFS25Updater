namespace NanoFS25Updater.UnitTests;

public sealed class ServersPageTests
{
    [Fact]
    public void NavigationAndTemplateIncludeServersBrowser()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        var commands = File.ReadAllText(FindApp("ServerProfileCommands.cs"));
        Assert.Contains("new(\"Servers\"", viewModel);
        Assert.Contains("Value=\"Servers\"", window);
        Assert.Contains("x:Key=\"ServersPage\"", pages);
        Assert.Contains("ManifestStore.ReadAsync", commands);
        Assert.Contains("CachedServerOverview", commands);
        Assert.Contains("ActivateServerFromBrowserAsync", commands);
        Assert.Contains("MoveServerProfileAsync", commands);
        Assert.DoesNotContain("new BitmapCache", File.ReadAllText(FindApp("HolidayLightsOverlay.cs")));
    }

    private static string FindApp(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NanoFS25Updater.App", name);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException(name);
    }
}
