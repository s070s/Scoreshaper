using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The app cannot be run by a test, so these read its source for the wiring of rules that Core holds.</summary>
public class EditorViewWiringTests
{
    private static string View => AppSource.File("EditorView.xaml.cs");

    private static XDocument ViewXaml => AppSource.XamlFiles().Single(file => file.Name == "EditorView.xaml").Document;

    private static string? Attribute(XElement element, string name) => element.Attributes().FirstOrDefault(found => found.Name.LocalName == name)?.Value;

    [Fact]
    public void EveryChoiceSwitch_LeavesTheKeyboardWithTheMusic_AndKeepsItsBinding()
    {
        var switches = ViewXaml.Descendants()
            .Where(element => element.Name.LocalName == "ListBox" && Attribute(element, "Style") == "{StaticResource SegmentedControl}").ToList();

        Assert.True(switches.Count >= 3);
        Assert.All(switches, list => Assert.Equal("OnUnfocusableChoiceMouseDown", Attribute(list, "PreviewMouseLeftButtonDown")));
        Assert.Contains("SetCurrentValue(ListBoxItem.IsSelectedProperty", AppSource.Method(View, "private void OnUnfocusableChoiceMouseDown"));
    }

    [Fact]
    public void TheGoButton_GivesTheKeyboardBack_AndARefusedNumberStaysSelected()
    {
        Assert.Contains("source == GoBarButton", View);
        Assert.Contains("GoToBox.SelectAll()", AppSource.Method(View, "private void SelectRefusedBarNumber"));
        Assert.Contains("SelectRefusedBarNumber", AppSource.Method(View, "private void OnGoToKeyDown"));
        Assert.Contains("Click=\"OnGoClick\"", AppSource.File("EditorView.xaml"));
    }

    [Fact]
    public void EveryBoxOfTheFretboardPane_GivesTheKeyboardBackOnEnter()
    {
        var pane = ViewXaml.Descendants().Single(element => Attribute(element, "Name") == "FretboardPanel");
        var boxes = pane.Descendants().Where(element => element.Name.LocalName == "TextBox").ToList();

        Assert.Equal(3, boxes.Count);
        Assert.All(boxes, box => Assert.Equal("OnPaneTextKeyDown", Attribute(box, "KeyDown")));
        Assert.Contains("FocusMusic()", AppSource.Method(View, "private void OnPaneTextKeyDown"));
    }

    [Fact]
    public void AHeldKey_IsAskedAbout_WhereEverKeysRun()
    {
        string roll = AppSource.File("PianoRollView.xaml.cs");

        Assert.Contains("IsHeldOnceKey(", AppSource.Method(View, "private void OnMusicKeyDown"));
        Assert.Contains("IsHeldOnceKey(", AppSource.Method(View, "private bool RunWindowKey"));
        Assert.Equal(2, roll.Split("EditorKeys.ActsOncePerPress(").Length - 1);
        Assert.Contains("e.IsRepeat && AppKeys.ActsOncePerPress(", AppSource.File("MainWindow.xaml.cs"));
    }

    [Fact]
    public void ADoubleClick_ActsOnTheRowUnderTheLeftButtonOnly()
    {
        Assert.Contains("ClickedRow.OfLeftClick(ToolFinderList", AppSource.Method(View, "private void OnFoundToolDoubleClick"));
        Assert.Contains("ChangedButton == MouseButton.Left", AppSource.Method(View, "private void OnSongTreeDoubleClick"));
        Assert.Contains("ClickedRow.OfLeftClick(LogList", AppSource.File("DetailsWindow.xaml.cs"));
        Assert.Contains("eventArgs.ClickCount == 1", AppSource.File("ChordLibraryWindow.xaml.cs"));
    }

    [Fact]
    public void AScreenWithAnotherScaling_SendsTheSizeAgain()
    {
        Assert.Contains("SendSize()", AppSource.Method(View, "protected override void OnDpiChanged"));
        Assert.Contains("SendSize()", AppSource.Method(AppSource.File("PianoRollView.xaml.cs"), "protected override void OnDpiChanged"));
    }
}
