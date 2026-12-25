using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C14-004 and R1-C18-009: every window that grows with its content fits the screen: the content scrolls, the buttons stay.</summary>
public class WindowFrameTests
{
    // The tool dialog has had its own frame from the start: its rows scroll and it limits its height itself.
    private const string ToolDialogFile = "ToolDialog.xaml";

    private static List<(string Name, XDocument Document)> GrowingWindows() => [.. AppSource.XamlFiles()
        .Where(file => file.Document.Root!.Name.LocalName == "Window" && file.Document.Root.Attribute("SizeToContent") is not null)];

    [Fact]
    public void EveryWindowThatGrowsWithItsContent_UsesTheFrame_WithItsButtonsInTheFooter()
    {
        var windows = GrowingWindows().Where(window => window.Name != ToolDialogFile).ToList();

        Assert.True(windows.Count >= 18, "the windows that size themselves");
        Assert.All(windows, window =>
        {
            var frame = window.Document.Root!.Elements().SingleOrDefault(element => element.Name.LocalName == "WindowFrame");
            Assert.True(frame is not null, $"{window.Name} does not use the frame");
            var footer = frame!.Elements().SingleOrDefault(element => element.Name.LocalName == "WindowFrame.Footer");
            Assert.True(footer is not null, $"{window.Name} has no footer");
            Assert.Same(footer, frame.Elements().Last());
        });
    }

    [Fact]
    public void TheFrame_ScrollsTheContent_AboveTheFooter()
    {
        string xaml = AppSource.File("App.xaml");
        int start = xaml.IndexOf("<Style TargetType=\"app:WindowFrame\">", StringComparison.Ordinal);
        Assert.True(start >= 0, "the frame's look");
        string style = xaml[start..xaml.IndexOf("</Style>", start, StringComparison.Ordinal)];

        int scrolled = style.IndexOf("<ScrollViewer", StringComparison.Ordinal);
        int footer = style.IndexOf("ContentSource=\"Footer\"", StringComparison.Ordinal);
        Assert.True(scrolled >= 0 && footer > scrolled, "Tab reaches the content before the buttons");
    }

    [Fact]
    public void TheFrame_LimitsTheHeightToTheOwnersScreen_AndKeepsTheBottomOnIt()
    {
        string code = AppSource.File("WindowFrame.cs");

        Assert.Contains("WindowPlacementKeeper.LimitHeight(window, window.Owner)", code);
        Assert.Contains("WindowPlacementKeeper.KeepBottomInside(window)", code);
    }

    [Fact]
    public void TheToolDialog_StillScrollsAndLimitsItsHeight()
    {
        Assert.Contains("<ScrollViewer", AppSource.File(ToolDialogFile));
        Assert.Contains("WindowPlacementKeeper.LimitHeight(this, Owner)", AppSource.File("ToolDialog.xaml.cs"));
    }
}
