namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C14-013: the keyboard gets into the Tracks, Keys and Off scale boxes, and comes back.</summary>
public class PopupKeyboardTests
{
    [Theory]
    [InlineData("EditorView.xaml.cs", "PopupKeyboard.Watch(TracksPopup,")]
    [InlineData("PianoRollView.xaml.cs", "PopupKeyboard.Watch(KeysPopup,")]
    [InlineData("PianoRollView.xaml.cs", "PopupKeyboard.Watch(OffScalePopup,")]
    public void TheBox_IsWatched(string file, string call)
    {
        Assert.Contains(call, AppSource.File(file));
    }

    [Fact]
    public void AnOpenedBoxTakesTheKeyboard_AndAClosedOneGivesItBackAfterTheKeyIsUp()
    {
        string code = AppSource.File("PopupKeyboard.cs");

        Assert.Contains("popup.Opened +=", code);
        Assert.Contains("FocusNavigationDirection.First", code);
        Assert.Contains("popup.Closed +=", code);
        Assert.Contains("Key.Escape", code);
        Assert.Contains("PreviewKeyUp +=", code);
    }
}
