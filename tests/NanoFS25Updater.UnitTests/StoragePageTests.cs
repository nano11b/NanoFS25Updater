namespace NanoFS25Updater.UnitTests;

public sealed class StoragePageTests
{
    [Fact]
    public void NavigationAndTemplateIncludeStorage()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        Assert.Contains("new(\"Storage\"", viewModel);
        Assert.Contains("Value=\"Storage\"", window);
        Assert.Contains("x:Key=\"StoragePage\"", pages);
        Assert.Contains("StorageOverview.Measure", File.ReadAllText(FindApp("StorageCommands.cs")));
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
