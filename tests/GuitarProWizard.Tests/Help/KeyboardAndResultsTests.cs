using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>The keyboard around a run, presses in the results table, Play with the keyboard, the Log page and the box of step 1.</summary>
public sealed class KeyboardAndResultsTests
{
    [Theory]
    [InlineData(true, true, true, RunReturn.Remembered)]
    [InlineData(true, false, true, RunReturn.Process)]
    [InlineData(false, true, true, RunReturn.Process)]
    [InlineData(false, false, false, RunReturn.Results)]
    public void AfterARun_TheKeyboardGoesBack_ElseToProcess_ElseToTheTable(bool isVisible, bool isEnabled, bool isProcessOn, RunReturn expected) =>
        Assert.Equal(expected, GoneButtonFocus.AfterRun(isVisible, isEnabled, isProcessOn));

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    public void StopRun_TakesTheKeyboardOnlyFromALostButton_AndWithTheKeyUp(bool isVisible, bool isEnabled, bool isKeyDown, bool takesIt) =>
        Assert.Equal(takesIt, GoneButtonFocus.StopRunTakesIt(isVisible, isEnabled, isKeyDown));

    [Fact]
    public void TheWindow_TellsTheRunKeyboardOfTheStartAndTheEndOfARun()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("runKeyboard.RunStarts();", window);
        Assert.Contains("runKeyboard.RunEnded();", window);
        string keyboard = AppSource.File("RunKeyboard.cs");
        Assert.Contains("GoneButtonFocus.StopRunTakesIt(", keyboard);
        Assert.Contains("GoneButtonFocus.AfterRun(", keyboard);
        Assert.Contains("PartList.Focus();", AppSource.File("PartsWindow.xaml.cs"));
        Assert.Contains("CloseButton.Focus();", AppSource.File("SongCheckWindow.xaml.cs"));
        Assert.Contains("FocusListOrName();", AppSource.File("PresetNameWindow.xaml.cs"));
    }

    [Theory]
    [InlineData(false, 0, false, false, RowPress.PassOn)]
    [InlineData(false, 3, false, false, RowPress.PassOn)]
    [InlineData(false, 3, true, false, RowPress.PassOn)]
    [InlineData(false, 3, false, true, RowPress.PassOn)]
    [InlineData(false, 3, true, true, RowPress.PassOn)]
    [InlineData(true, 1, false, false, RowPress.PassOn)]
    [InlineData(true, 3, false, false, RowPress.ChooseAloneAtRelease)]
    [InlineData(true, 1, true, false, RowPress.TakeOutAtRelease)]
    [InlineData(true, 3, true, false, RowPress.TakeOutAtRelease)]
    [InlineData(true, 1, false, true, RowPress.PassOn)]
    [InlineData(true, 3, false, true, RowPress.PassOn)]
    [InlineData(true, 1, true, true, RowPress.PassOn)]
    [InlineData(true, 3, true, true, RowPress.PassOn)]
    public void APressOnARow_HoldsBackWhatWouldChangeTheChoiceBeforeADrag(bool isChosen, int chosen, bool control, bool shift, RowPress expected) =>
        Assert.Equal(expected, ResultsClick.PressOf(isChosen, chosen, control, shift));

    [Fact]
    public void TheClickedRow_LeadsTheChosenRows_AndNoneIsLost() =>
        Assert.Equal(["three", "one", "two"], ResultsClick.ClickedFirst("three", ["one", "two", "three"]));

    [Fact]
    public void TheTable_UsesThePressRule_AndKeepsTheMoveFromItself()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("ResultsClick.PressOf(", AppSource.Method(window, "private void OnResultsMouseDown("));
        Assert.Contains("eventArgs.Handled = true;", AppSource.Method(window, "private void OnResultsMouseMove("));
        Assert.Contains("ChooseForTheMenu(row);", AppSource.Method(window, "private void OnResultsRightMouseDown("));
        Assert.Contains("eventArgs.CursorLeft < 0", AppSource.Method(window, "private void OnResultsContextMenuOpening("));
    }

    [Theory]
    [InlineData(FileStatus.Pending)]
    [InlineData(FileStatus.Failed)]
    public void APartThatCannotPlay_HasItsReason(FileStatus status) => Assert.NotEqual("", PartPlayback.WhyNotPlayable(status, []));

    [Fact]
    public void SpaceOnAPartThatCannotPlay_TellsTheReason_AndSoDoesAFailedPlay()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("Announce(viewModel.PlayToolTip, \"PlayOff\");", AppSource.Method(window, "private void OnPlayKeyDown("));
        Assert.Contains("Announce(viewModel.PlayProblem, \"PlayFailed\");", window);
    }

    [Theory]
    [InlineData(80, 20, 100, true)]
    [InlineData(79, 20, 100, true)]
    [InlineData(10, 20, 100, false)]
    [InlineData(0, 20, 5, true)]
    public void TheLogIsFollowed_OnlyAtItsEnd(double offset, double page, double whole, bool isAtEnd) =>
        Assert.Equal(isAtEnd, LogFollow.IsAtEnd(offset, page, whole));

    [Fact]
    public void TheLogPage_AsksBeforeTheFirstLine_AndMovesBackWhatWasTakenAway()
    {
        string page = AppSource.File("DetailsWindow.xaml.cs");

        Assert.Contains("wasAtEnd = IsAtEnd();", page);
        Assert.Contains("viewer.ScrollToVerticalOffset(viewer.VerticalOffset - removed);", page);
    }

    [Theory]
    [InlineData("", true, true)]
    [InlineData("", false, false)]
    [InlineData(@"C:\Songs", false, true)]
    public void TheFolderBox_StaysWhileThePersonIsInIt(string typed, bool isInUse, bool showsBox) =>
        Assert.Equal(showsBox, FolderPaths.ShowsBox(typed, isInUse));

    [Fact]
    public void Step1_ShowsTheBoxByThatRule()
    {
        string xaml = AppSource.File("MainWindow.xaml");

        Assert.Contains("Binding ShowsSongsFolderBox", xaml);
        Assert.Contains("Binding ShowsSongsFolderButton", xaml);
        Assert.Contains("LostFocus=\"OnSongsFolderPanelLostFocus\"", xaml);
        Assert.Contains("FocusManager.GetFocusedElement(this)", AppSource.File("MainWindow.xaml.cs"));
    }
}
