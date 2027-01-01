using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Windows restarts while a tool window shows a change: what is asked, what is saved and which backup copies are made or removed.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class LeavingAtShutdownTests
{
    private const int Snare = 38;
    private const int ElectricSnare = 40;

    private static readonly EditorTool Insert = new("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
        (screen, values) => screen.Apply(new InsertBarsCommand(0, 1)));

    private static EditorScreen Open() =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AToolWindowsShownChange_IsKnown_AndCanBeTakenBack(bool hadChanges)
    {
        var screen = Open();
        if (hadChanges)
        {
            screen.Apply(new InsertBarsCommand(0, 1));
        }

        int bars = screen.Score.MasterBars.Count;
        var trial = new ToolTrial(screen, Insert);
        Assert.True(trial.Try(ToolValues.Defaults([])).Success);

        Assert.Equal(hadChanges, screen.ShownChange!.HadUnsavedChanges);
        screen.ShownChange.TakeBack();

        Assert.Equal(bars, screen.Score.MasterBars.Count);
        Assert.Equal(hadChanges, screen.History.IsModified);
        Assert.Null(screen.ShownChange);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AShownChange_IsNoLongerShown_AfterOkOrCancel(bool cancels)
    {
        var screen = Open();
        var trial = new ToolTrial(screen, Insert);
        var values = ToolValues.Defaults([]);
        trial.Try(values);
        Assert.NotNull(screen.ShownChange);

        if (cancels)
        {
            trial.Cancel();
        }
        else
        {
            Assert.True(trial.Keep(values));
        }

        Assert.Null(screen.ShownChange);
    }

    [Fact]
    public void TheKitMapsShownChange_IsKnown_AndCanBeTakenBack()
    {
        var screen = KitMapWindowTests.OpenNewDrums(Snare);
        bool hadChanges = screen.History.IsModified;
        int steps = screen.History.UndoSteps;
        var state = new KitMapWindowState(screen, 1);
        state.Rows.Remove(state.Rows.Single(row => row.DrumId == ElectricSnare));
        state.Rows.Single(row => row.DrumId == Snare).Sound = ElectricSnare;
        Assert.Equal("", state.Show());

        Assert.Equal(hadChanges, screen.ShownChange!.HadUnsavedChanges);
        screen.ShownChange.TakeBack();

        Assert.Equal(steps, screen.History.UndoSteps);
        Assert.Null(screen.ShownChange);
    }

    [Theory]
    [InlineData(true, true, false, "Copy")]
    [InlineData(true, true, true, "Nothing")]
    [InlineData(false, true, false, "RemoveCopies")]
    [InlineData(false, true, true, "Nothing")]
    [InlineData(false, false, false, "Nothing")]
    [InlineData(true, false, false, "Nothing")]
    public void ABackupTick_CopiesRemovesOrWaits(bool hasUnsavedChanges, bool changedSinceBackup, bool isShownOverSavedSong, string expected)
    {
        Assert.Equal(expected, EditorBackups.TickFor(demoEdition: false, hasUnsavedChanges, changedSinceBackup, isShownOverSavedSong).ToString());
    }

    [Fact]
    public void AfterLeavingIsAgreed_ClosingAsksNothingMore()
    {
        int questions = 0;
        var guard = new EditorCloseGuard(() => { }, () =>
        {
            questions++;
            return false;
        });
        Assert.False(guard.IsLeavingAgreed);

        guard.AgreeLeaving();

        Assert.True(guard.IsLeavingAgreed);
        Assert.True(guard.ConfirmClose(isWaitingForRun: false, isRecording: true));
        Assert.Equal(0, questions);
    }

    [Fact]
    public void TheApp_TakesAShownChangeBackBeforeItAsks_AndRemembersTheAnswerAtShutdown()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");
        string leave = AppSource.Method(editor, "public bool ConfirmLeave(EditorLeaving leaving)");
        string window = AppSource.File("MainWindow.xaml.cs");
        string ending = AppSource.Method(window, "private void OnSessionEnding(");
        string closing = AppSource.Method(window, "private void OnClosing(");

        int takeBack = leave.IndexOf("screen?.ShownChange?.TakeBack();", StringComparison.Ordinal);
        Assert.True(takeBack >= 0 && takeBack < leave.IndexOf("PianoRoll.FinishRecordingNow();", StringComparison.Ordinal));
        int asked = ending.IndexOf("ConfirmLeaveAudio()", StringComparison.Ordinal);
        Assert.True(ending.IndexOf("closeGuard.AgreeLeaving();", StringComparison.Ordinal) > asked);
        Assert.Contains("viewModel.Editor.RemoveCopiesOnLeaving();", ending);
        int agreed = closing.IndexOf("closeGuard.IsLeavingAgreed", StringComparison.Ordinal);
        Assert.True(agreed >= 0 && agreed < closing.IndexOf("closeGuard.ConfirmClose", StringComparison.Ordinal));
        Assert.Contains("EditorBackups.TickFor(", AppSource.File("ViewModels", "EditorViewModel.Backups.cs"));
    }
}
