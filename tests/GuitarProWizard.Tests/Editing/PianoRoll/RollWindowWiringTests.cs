namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The window's side of the roll's rules, which the test project cannot run: the source of the App is read.</summary>
public sealed class RollWindowWiringTests
{
    private static string Editor => AppSource.File("ViewModels", "EditorViewModel.cs");

    private static string RollHost => AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs");

    private static string RollMouse => AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs");

    [Fact]
    public void ARightClickPutsTheCursorOnTheNote_AndHoldsItWhileTheMenuIsOpen()
    {
        string noteMenu = AppSource.Method(RollMouse, "private void OpenNoteMenu(");

        Assert.Contains("host.HoldForMenu();\n        sync?.PlaceCursorOn(item);", noteMenu);
        Assert.Contains("host.ShowCursorFromRoll();", noteMenu);
        Assert.Contains("ShowNoteMenu(MouseTick());", noteMenu);
        Assert.Contains("host.HoldForMenu();", AppSource.Method(RollMouse, "private void OpenEmptyMenu("));
        Assert.Contains("host.HoldForMenu();", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs"), "public bool OpenMenuByKey("));
        string shown = AppSource.Method(AppSource.File("PianoRollView.xaml.cs"), "private void ShowMenu(");
        Assert.Contains("Model?.TakeMenuHold()", shown);
        Assert.Contains("DispatcherPriority.Background, () => hold?.Dispose()", shown);
    }

    [Fact]
    public void ThePageIsNotTurnedWhileADragRuns_OrTheScoreButtonIsDown()
    {
        string tick = AppSource.Method(Editor, "private void OnPlayTick(");

        Assert.Contains("PianoRoll.IsGestureActive || mouse?.IsPressed == true", tick);
        Assert.Contains("follows: transport.FollowsNow(isHolding)", tick);
        Assert.Contains("transport.Follow(isHolding)", tick);
        Assert.Contains("LostMouseCapture=\"OnMusicLostCapture\"", AppSource.File("EditorView.xaml"));
        Assert.Contains("OnMusicLostCapture(object sender, MouseEventArgs eventArgs) => Model?.ReleaseClick();", AppSource.File("EditorView.xaml.cs"));
    }

    [Fact]
    public void AMoveOfTheEditorShowsTheCursorInTheRoll_ButNotOneMadeOnTheRollsRuler_OrWhilePlayingScrolls()
    {
        Assert.Contains("RevealCursorInRoll();", AppSource.Method(Editor, "private void ShowCursorMove("));
        string reveal = AppSource.Method(Editor, "private void RevealCursorInRoll(");
        Assert.Contains("transport?.FollowsNow(isHolding: false) == true", reveal);
        Assert.Contains("RevealCursorInRoll(includePitches: true);", AppSource.Method(Editor, "private bool RunKeyRow("));
        Assert.Contains("RevealCursorInRoll(includePitches: true);", AppSource.Method(Editor, "private void Run(Func<EditorToolbar"));
        string ruler = AppSource.Method(RollHost, "public void MovePlayPosition(");
        Assert.Contains("ShowCursorMoveInScore();", ruler);
        Assert.DoesNotContain("ShowCursorMove();", ruler);
        Assert.Contains("RollFollow.RevealCursor(", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Keys.cs"), "public void RevealCursorInView("));
    }

    [Fact]
    public void TheActiveTrackIsKeptOnce_AndEveryChoiceGoesToTheTrack()
    {
        Assert.DoesNotContain("ActiveTrackIndex", Editor);
        Assert.Contains("GoToTrack(track);", AppSource.Method(Editor, "private void ChooseTrack("));
        Assert.Contains("GoToTrack(index);", AppSource.File("ViewModels", "EditorViewModel.Actions.cs"));
        Assert.Contains("ActivateTrackFromRoll(int track) => GoToTrack(track, scrollsRoll: false, scrollsScore: false);", RollHost);
        Assert.DoesNotContain("ActiveTrackIndex", AppSource.File("ViewModels", "EditorViewModel.Review.cs"));
    }

    [Fact]
    public void AMergedMidiFileHandsItsSentenceBack_AndADropShowsIt()
    {
        string input = AppSource.File("ViewModels", "PianoRollViewModel.Input.cs");

        Assert.Contains("RollMidiImport.AddedResult(isDone, host.RollEditSentence,", AppSource.Method(input, "private EditResult AddMidiFile("));
        Assert.Contains("host.ShowNotice(result.Message);", input);
        Assert.Contains("RollEditSentence = ", AppSource.Method(RollHost, "private void ShowRollResult("));
    }

    [Fact]
    public void TheRollsPlainKeys_AskTheSharedRuleAboutShift()
    {
        string keys = AppSource.Method(AppSource.File("PianoRollView.xaml.cs"), "private static bool HandleRollScopeKey(");

        Assert.Contains("RollEditorKeys.RollRowOf(", keys);
        Assert.Contains("model.IsKeyboardPiano", keys);
    }
    [Fact]
    public void TheStampButtonsTip_SaysHowToPlaceAChordWithTheKeyboard()
    {
        string scale = AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs");

        Assert.Contains("Enter places it at the mouse.\", EditorAction.RollStamp)", scale, StringComparison.Ordinal);
        Assert.DoesNotContain("StampHint", scale, StringComparison.Ordinal);
    }
}
