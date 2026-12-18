namespace NanoFS25Updater.UnitTests;

public sealed class ModLibraryPageTests
{
    [Fact]
    public void NavigationAndTemplateIncludeModLibrary()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        var commands = File.ReadAllText(FindApp("ModLibraryCommands.cs"));
        Assert.Contains("new(\"Mod Library\"", viewModel);
        Assert.Contains("Value=\"Mod Library\"", window);
        Assert.Contains("x:Key=\"ModLibraryPage\"", pages);
        Assert.Contains("ModLibraryIndex.Build", commands);
        Assert.Contains("RefreshModLibraryAsync", commands);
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
