namespace NanoFS25Updater.UnitTests;

public sealed class StartupSafetyTests
{
    [Fact]
    public void HolidayOverlayDoesNotUseBitmapCache()
    {
        var source = File.ReadAllText(FindApp("HolidayLightsOverlay.cs"));
        Assert.DoesNotContain("new BitmapCache", source);
        Assert.DoesNotContain("CacheMode =", source);
        Assert.Contains("Intentionally avoids", source);
    }

    [Fact]
    public void MainWindowVerifiesShellAfterContentRendered()
    {
        var source = File.ReadAllText(FindApp("MainWindow.xaml.cs"));
        Assert.Contains("ContentRendered", source);
        Assert.Contains("VerifyShellRendered", source);
    }

    [Fact]
    public void VersionIsOneFourZero()
    {
        var props = File.ReadAllText(FindRepo("Directory.Build.props"));
        Assert.Contains("<Version>1.5.0</Version>", props);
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

    private static string FindRepo(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, name);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException(name);
    }
}
