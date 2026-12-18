namespace NanoFS25Updater.UnitTests;

public sealed class AutomationPageTests
{
    [Fact]
    public void NavigationGroupsAndNotificationsPageExist()
    {
        var viewModel = File.ReadAllText(FindApp("MainViewModel.cs"));
        var window = File.ReadAllText(FindApp("MainWindow.xaml"));
        var pages = File.ReadAllText(FindApp("Pages.xaml"));
        Assert.Contains("NavigationGroups", viewModel);
        Assert.Contains("new(\"Notifications\"", viewModel);
        Assert.Contains("ItemsSource=\"{Binding NavigationGroups}\"", window);
        Assert.Contains("Value=\"Notifications\"", window);
        Assert.Contains("x:Key=\"NotificationsPage\"", pages);
        Assert.Contains("PreviewSyncCommand", pages);
        Assert.Contains("SyncScheduleMode", pages);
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
