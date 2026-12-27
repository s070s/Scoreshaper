using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

public class ToolTrialTests
{
    private const string OneGuitar = "\\title \"Trial\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    // Puts an empty bar before the bar the setting names: one command, so one undo step.
    private static readonly EditorTool Sample = new("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
        (screen, values) => screen.Apply(new InsertBarsCommand(values.Int("bar") - 1, 1)))
    {
        Fields = [ToolField.Number("bar", "Bar", 1, 1, 2), ToolField.Choice("do", "Do", "Insert", "Insert", "Save the bar")],
    };

    private static EditorScreen OpenSelected()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static ToolValues Bar(int bar, string action = "Insert") =>
        new(new Dictionary<string, string> { ["bar"] = bar.ToString(System.Globalization.CultureInfo.InvariantCulture), ["do"] = action });

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Cancel_PutsTheLoopBack_AlsoWhenTheShownChangeMovedOrTookOutItsBars(bool withRoll, bool deletes)
    {
        var screen = OpenSelected();
        using var sync = withRoll ? new RollSync(screen) : null;
        screen.RollSync = sync;
        var loop = new RollTimeRange(0, 7680);
        screen.SetLoop(loop);
        var tool = deletes ? Sample with { Run = (song, _) => song.Apply(new DeleteBarsCommand(0, 0)) } : Sample;
        var trial = new ToolTrial(screen, tool);
        Assert.True(trial.Try(Bar(1)).Success);

        trial.Cancel();

        Assert.Equal(loop, screen.Loop);
    }

    [Fact]
    public void Cancel_ShowsTheTracksThatWereShown_WhenTheShownChangeTookATrackOut()
    {
        const string fiveTracks = "\\title \"T\" . \\track \"A\" 1.1 | \\track \"B\" 1.1 | \\track \"C\" 1.1 | \\track \"D\" 1.1 | \\track \"E\" 1.1 |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(fiveTracks), "", SongPlace.New, [], []));
        screen.SetTracks([1, 4]);
        var trial = new ToolTrial(screen, Sample with { Run = (song, _) => song.Apply(new DeleteTrackCommand(2)) });
        Assert.True(trial.Try(Bar(1)).Success);

        trial.Cancel();

        Assert.Equal([1, 4], screen.ShownTracks);
    }

    [Fact]
    public void Try_ShowsTheChange_AndAnotherTryReplacesIt_SoOnlyOneChangeIsEverInTheSong()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);

        Assert.True(trial.Try(Bar(1)).Success);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.True(trial.Try(Bar(2)).Success);

        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void TakeBackShown_PutsBackTheSong_KeepsTheRedoList_AndTheNextTryShowsTheChangeAgain()
    {
        var screen = OpenSelected();
        screen.Apply(new InsertBarsCommand(0, 1));
        screen.Undo();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(2));

        trial.TakeBackShown();

        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Null(trial.Shown);
        Assert.Equal(0, screen.History.RedoSteps);
        trial.Try(Bar(2));
        Assert.Equal(3, screen.Score.MasterBars.Count);
        trial.Cancel();
        Assert.Equal(1, screen.History.RedoSteps);
    }

    [Fact]
    public void AShownChangeThatIsTakenBack_LeavesThePictureBehind_UntilItIsDrawn()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);
        trial.TakeBackShown();
        Assert.False(trial.IsPictureBehind);
        Assert.True(trial.Try(Bar(1)).Success);

        // What the dialog does when a setting changes to one that cannot be tried.
        trial.TakeBackShown();

        Assert.False(ToolTrial.CanTry(Sample, Bar(1, "Save the bar")));
        Assert.Null(trial.Shown);
        Assert.True(trial.IsPictureBehind);
        trial.PictureDrawn();
        Assert.False(trial.IsPictureBehind);
    }

    [Fact]
    public void TheDialog_DrawsTheMusic_AlsoWhenTheChangeWasTakenOutBefore()
    {
        string takeBack = AppSource.Method(AppSource.File("ToolDialog.xaml.cs"), "private void TakeBackShown(");

        Assert.Contains("trial.Shown is null && !trial.IsPictureBehind", takeBack);
        Assert.Contains("DrawTrial(trial);", takeBack);
    }

    [Fact]
    public void Keep_WithTheShownSettings_LeavesTheChangeAsOneUndoStep_AndWithOtherSettingsTakesItBack()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(1));

        Assert.False(trial.Keep(Bar(2)));
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(0, screen.History.UndoSteps);

        trial.Try(Bar(1));
        Assert.True(trial.Keep(Bar(1)));
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_PutsBackTheSong_TheSelection_AndTheRedoList()
    {
        var screen = OpenSelected();
        screen.Apply(new InsertBarsCommand(0, 1));
        screen.Undo();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        int selectedBefore = screen.Selection.Items.Count;
        var trial = new ToolTrial(screen, Sample);

        trial.Try(Bar(2));
        trial.Cancel();

        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(1, screen.History.RedoSteps);
        Assert.Equal(selectedBefore, screen.Selection.Items.Count);
    }

    [Fact]
    public void ARunThatWouldSaveSomething_IsNeverTried_OnlyRunOnOk()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);

        Assert.False(ToolTrial.CanTry(Sample, Bar(1, "Save the bar")));
        Assert.False(trial.Try(Bar(1, "Save the bar")).Success);
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.False(trial.Keep(Bar(1, "Save the bar")));
    }

    [Fact]
    public void PitchRange_HasNoShowTheChangeBox_BecauseItsRedNotesAreNeverShownBeforeOk()
    {
        var tool = EditorTools.Registry.ForId("pitch-range")!;

        Assert.True(tool.NoTrial);
        Assert.False(ToolTrial.CanTry(tool, ToolValues.Defaults(tool.Fields)));
    }

    [Fact]
    public void EveryRollViewPlaybackAndFileTool_IsNeverTried_BecauseCancelCannotTakeItsEffectBack()
    {
        var outsideTheUndoHistory = EditorTools.Registry.All.Where(tool =>
            tool.Group is RollViewTools.ViewGroup or RollViewTools.PlaybackGroup
            || tool.Run.Method.DeclaringType == typeof(RollViewTools)
            || tool.Run.Method.DeclaringType == typeof(RollMidiExportTool)
            || tool.Id is "merge-midi" or "out-of-scale-notes"
            // Their copy fills a clipboard that undo does not track.
            || tool.Id is "copy-paste-curve" or "copy-lane-values").ToList();

        Assert.Contains(outsideTheUndoHistory, tool => tool.Id == "export-selection-midi");
        Assert.Contains(outsideTheUndoHistory, tool => tool.Id == "play-from-bar");
        Assert.All(outsideTheUndoHistory, tool => Assert.True(tool.NoTrial, $"{tool.Id} may run before OK."));
        Assert.All(outsideTheUndoHistory, tool => Assert.False(ToolTrial.CanTry(tool, ToolValues.Defaults(tool.Fields)), tool.Id));
    }

    [Fact]
    public void TryingTheMidiExport_RunsNothing_NotEvenItsRefusal()
    {
        var screen = OpenSelected();
        var export = EditorTools.Registry.ForId("export-selection-midi")!;
        var trial = new ToolTrial(screen, export);

        var result = trial.Try(ToolValues.Defaults(export.Fields));

        // A run would say why it cannot (no roll here); a trial that does not run says nothing.
        Assert.False(result.Success);
        Assert.Equal("", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_LeavesAStepMadeAfterTheShownChange()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(1));
        screen.Apply(new InsertBarsCommand(0, 1));

        trial.Cancel();

        Assert.Equal(4, screen.Score.MasterBars.Count);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_AfterAStepOfItsOwnCameAfterTheTrial_DoesNotBringBackTheOldRedoList()
    {
        var screen = OpenSelected();
        screen.Apply(new InsertBarsCommand(0, 1));
        screen.Undo();
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(1));
        screen.Apply(new InsertBarsCommand(0, 1));

        trial.Cancel();

        Assert.Equal(0, screen.History.RedoSteps);
    }

    private const string FourBars = "\\title \"Trial\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | 0.6 2.5 2.4 3.5 | 2.6 3.6 3.6 3.6 | 0.6 2.5 2.4 3.5 |";

    private static readonly EditorTool Section = EditorTools.Registry.ForId("section")!;

    private static EditorScreen OpenFourBars()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FourBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static ToolValues SectionOn(int bar) => ToolValues.Defaults(Section.Fields)
        .With("bar", bar.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .With("letter", "C")
        .With("name", "Bridge");

    [Fact]
    public void Cancel_LeavesTheCursorWhereTheWindowWasOpened_WhenTheShownChangeWasInAnotherBar()
    {
        var screen = OpenFourBars();
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();
        var trial = new ToolTrial(screen, Section);
        Assert.True(trial.Try(SectionOn(3)).Success);

        trial.Cancel();

        Assert.Equal((0, 2), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    [Fact]
    public void TheNextTry_StartsFromTheCursorOfTheOpening_SoTheMarkerOfThatBarMoves()
    {
        var screen = OpenFourBars();
        Assert.True(screen.Apply(new SetSectionCommand(0, new SectionMarker("A", "Verse"))).Success);
        screen.Cursor.GoToBar(0);
        var trial = new ToolTrial(screen, Section);
        Assert.True(trial.Try(SectionOn(2)).Success);

        Assert.True(trial.Try(SectionOn(3)).Success);
        Assert.True(trial.Keep(SectionOn(3)));

        Assert.True(SectionMarker.Of(screen.Score.MasterBars[0]).IsEmpty);
        Assert.True(SectionMarker.Of(screen.Score.MasterBars[1]).IsEmpty);
        Assert.Equal("Bridge", SectionMarker.Of(screen.Score.MasterBars[2]).Name);
    }

    [Fact]
    public void ATryOnABarThatHasAMarker_IsRefused_AndTheMarkerStaysUnderTheNextTry()
    {
        var screen = OpenFourBars();
        Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("B", "Chorus"))).Success);
        screen.Cursor.GoToBar(0);
        var trial = new ToolTrial(screen, Section);
        Assert.Equal("Bar 2 has a marker already: put the cursor in that bar to change it.", trial.Try(SectionOn(2)).Message);

        Assert.True(trial.Try(SectionOn(3)).Success);
        Assert.True(trial.Keep(SectionOn(3)));

        Assert.Equal("Chorus", SectionMarker.Of(screen.Score.MasterBars[1]).Name);
        Assert.Equal("Bridge", SectionMarker.Of(screen.Score.MasterBars[2]).Name);
    }

    [Fact]
    public void Keep_LeavesTheCursorWhereTheToolPutIt()
    {
        var screen = OpenFourBars();
        var moving = Sample with
        {
            Run = (song, _) =>
            {
                var result = song.Apply(new InsertBarsCommand(0, 1));
                song.Cursor.GoToBar(3);
                return result;
            },
        };
        var trial = new ToolTrial(screen, moving);
        trial.Try(Bar(1));

        Assert.True(trial.Keep(Bar(1)));

        Assert.Equal(3, screen.Cursor.Bar);
    }

    [Fact]
    public void ARefusedTry_MovesNothing_AndNeitherDoesCancelAfterIt()
    {
        var screen = OpenFourBars();
        screen.Cursor.GoToBar(1);
        var trial = new ToolTrial(screen, Section);

        Assert.False(trial.Try(SectionOn(9)).Success);
        Assert.Equal(1, screen.Cursor.Bar);
        trial.Cancel();

        Assert.Equal(1, screen.Cursor.Bar);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Keep_WithOtherSettings_GivesTheRedoListBack_ForTheRunThatMayBeRefused()
    {
        var screen = OpenSelected();
        screen.Apply(new InsertBarsCommand(0, 1));
        screen.Undo();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(1));

        Assert.False(trial.Keep(Bar(2)));

        Assert.Equal(1, screen.History.RedoSteps);
    }


    [Fact]
    public void ATextThatBeginsWithASavingWord_IsStillShown_AndASavingChoiceIsNot()
    {
        var titled = Sample with { Fields = [ToolField.Text("title", "Title", "")] };
        var library = EditorTools.Registry.ForId("pattern-library")!;

        Assert.True(ToolTrial.CanTry(titled, new ToolValues().With("title", "Move Over")));
        Assert.True(ToolTrial.CanTry(titled, new ToolValues().With("title", "Save me")));
        Assert.False(ToolTrial.CanTry(Sample, Bar(1, "Save the bar")));
        Assert.False(ToolTrial.CanTry(library, ToolValues.Defaults(library.Fields).With("action", "Delete the pattern")));
    }
}
