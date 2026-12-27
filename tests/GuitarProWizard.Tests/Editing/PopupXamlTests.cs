using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The pop-ups of the windows: round corners without black behind them, and a second click on the opening button closes (SS-QB-C14-C01).</summary>
public class PopupXamlTests
{
    private static readonly XName ElementName = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");

    [Fact]
    public void EveryPopup_AllowsTransparency()
    {
        var popups = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants().Where(element => element.Name.LocalName == "Popup"))
            .ToList();

        var opaque = popups.Where(popup => popup.Attribute("AllowsTransparency")?.Value != "True").Select(popup => popup.Attribute(ElementName)?.Value);

        Assert.NotEmpty(popups);
        Assert.Empty(opaque);
    }

    [Theory]
    [InlineData("EditorView.xaml", "GoToButton", "GoToPopup")]
    [InlineData("EditorView.xaml", "TracksButton", "TracksPopup")]
    [InlineData("PianoRollView.xaml", "KeysButton", "KeysPopup")]
    [InlineData("PianoRollView.xaml", "OffScaleButton", "OffScalePopup")]
    public void TheButtonOfAPopup_TakesNoClickWhileItIsOpen(string fileName, string button, string popup)
    {
        var document = AppSource.XamlFiles().Single(file => file.Name == fileName).Document;

        var opener = document.Descendants().Single(element => element.Attribute(ElementName)?.Value == button);

        Assert.Equal($"{{Binding IsOpen, ElementName={popup}, Converter={{StaticResource Reversed}}}}", opener.Attribute("IsHitTestVisible")?.Value);
    }
}
