namespace NanoFS25Updater.UnitTests;

public sealed class TransferViewSourceTests
{
    [Fact]
    public void MainViewModelKeepsCollectionViewSourceFieldsForTransferViews()
    {
        var source = File.ReadAllText(FindMainViewModel());
        Assert.Contains("private readonly CollectionViewSource _activeDownloadsSource", source);
        Assert.Contains("private readonly CollectionViewSource _pendingDownloadsSource", source);
        Assert.Contains("private readonly CollectionViewSource _failedDownloadsSource", source);
        Assert.Contains("private readonly CollectionViewSource _downloadHistorySource", source);
        Assert.Contains("_activeDownloadsSource.Source = Transfers", source);
        Assert.Contains("_pendingDownloadsSource.Source = Transfers", source);
        Assert.Contains("_failedDownloadsSource.Source = Transfers", source);
        Assert.Contains("_downloadHistorySource.Source = Transfers", source);
        Assert.DoesNotContain("ActiveDownloads = new CollectionViewSource { Source = Transfers }.View", source);
        Assert.DoesNotContain("DownloadHistory = new CollectionViewSource { Source = Transfers }.View", source);
    }

    private static string FindMainViewModel()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NanoFS25Updater.App", "MainViewModel.cs");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("MainViewModel.cs was not found above the test output directory.");
    }
}
