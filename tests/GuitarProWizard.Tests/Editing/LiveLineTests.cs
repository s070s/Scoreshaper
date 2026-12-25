using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C18-006: a line marked to be spoken is really announced.</summary>
public class LiveLineTests
{
    // MainWindow raises the event for these itself (AnnounceChangeOf).
    private static readonly string[] AnnouncedByTheWindow = ["WatchingNoticeText", "StoppingNoticeText", "RunSizeNoticeText"];

    [Fact]
    public void ALiveSettingAlone_IsOnlyOnTheLinesTheWindowAnnounces()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var silent = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants()
                .Where(element => element.Attribute("AutomationProperties.LiveSetting") is not null)
                .Where(element => file.Name != "MainWindow.xaml" || !AnnouncedByTheWindow.Contains((string?)element.Attribute(x + "Name")))
                .Select(element => $"{file.Name}: {element}"));

        Assert.Empty(silent);
    }

    [Fact]
    public void AResultLineOfSeveralRuns_WatchesItsBoundText()
    {
        var resultLines = AppSource.XamlFiles().Single(file => file.Name == "SettingsPage.xaml").Document.Descendants()
            .Where(element => element.Name.LocalName == "TextBlock" && element.Elements().Any(run => (string?)run.Attribute("Text") == "Result:"))
            .ToList();

        Assert.NotEmpty(resultLines);
        Assert.All(resultLines, line => Assert.Contains(line.Attributes(), attribute => attribute.Name.LocalName == "LiveText.Watched"));
    }

    [Fact]
    public void ASaveNoticeSaidTwice_IsEmptiedFirst()
    {
        string code = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("SaveNoticeText = \"\";", AppSource.Method(code, "private void ShowSaveNotice("));
    }
}
