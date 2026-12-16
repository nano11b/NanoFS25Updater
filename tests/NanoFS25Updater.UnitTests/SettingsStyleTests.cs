using System.Xml.Linq;

namespace NanoFS25Updater.UnitTests;

public sealed class SettingsStyleTests
{
    [Fact]
    public void SettingsStylesAreDeclaredAfterTheResourcesTheyReference()
    {
        var styles = XDocument.Load(FindStyles());
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var elements = styles.Root!.Elements().ToList();

        int IndexOfKey(string key) => elements.FindIndex(element => (string?)element.Attribute(xaml + "Key") == key);
        int IndexOfImplicitTextBlock() => elements.FindIndex(element =>
            element.Name.LocalName == "Style"
            && (string?)element.Attribute("TargetType") == "TextBlock"
            && element.Attribute(xaml + "Key") is null);

        var implicitTextBlock = IndexOfImplicitTextBlock();
        var subtle = IndexOfKey("Subtle");
        var settingsStatus = IndexOfKey("SettingsStatus");
        var pathText = IndexOfKey("PathText");
        var settingsInput = IndexOfKey("SettingsInput");
        var addressInput = IndexOfKey("AddressInput");

        Assert.True(implicitTextBlock >= 0, "The implicit TextBlock style must exist.");
        Assert.True(subtle > implicitTextBlock, "Subtle must be declared after the implicit TextBlock style.");
        Assert.True(pathText > implicitTextBlock, "PathText must be declared after the implicit TextBlock style.");
        Assert.True(settingsStatus > subtle, "SettingsStatus must be declared after Subtle so the Settings page can resolve its base style.");
        Assert.True(addressInput > settingsInput, "AddressInput must be declared after SettingsInput.");
        Assert.True(IndexOfKey("StatusBadge") > IndexOfKey("StatusChip"), "StatusBadge must build on StatusChip.");
        Assert.True(IndexOfKey("Secondary") > IndexOfKey("Action"), "Secondary must be declared after Action.");
        Assert.True(IndexOfKey("Destructive") > IndexOfKey("Action"), "Destructive must be declared after Action.");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "SuccessBrush");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "WarningBrush");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "InfoBrush");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "FocusBrush");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "Elevated");
        Assert.Contains(elements, element => (string?)element.Attribute(xaml + "Key") == "Sidebar");
        Assert.True(IndexOfKey("EmptyState") > IndexOfKey("Card"), "EmptyState must be declared after Card.");
        Assert.True(IndexOfKey("WarningBanner") > IndexOfKey("Banner"), "WarningBanner must be declared after Banner.");
        Assert.True(IndexOfKey("SearchField") > IndexOfKey("SettingsInput"), "SearchField must be declared after SettingsInput.");
    }

    private static string FindStyles()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "NanoFS25Updater.App", "Styles.xaml");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException("Styles.xaml was not found above the test output directory.");
    }
}
