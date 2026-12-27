using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

public class RepeatLastToolTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string NoToolYet = "Use a tool first, then it can be repeated.";

    private static readonly EditorMenuState NothingRunYet = new(true, true, true, true, true, true, true, true, true, true);

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RepeatLast)!;

    [Fact]
    public void RepeatLast_IsOffWithATooltipUntilAToolHasRun_AndOnAfterwards()
    {
        var line = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat last tool");

        Assert.False(EditorMenuBar.IsEnabled(line, NothingRunYet));
        Assert.Equal(NoToolYet, EditorMenuBar.DisabledTip(line, NothingRunYet));
        var afterASelectionTool = NothingRunYet with { LastToolNeeds = ToolNeeds.Selection };
        Assert.True(EditorMenuBar.IsEnabled(line, afterASelectionTool));
        Assert.Equal("", EditorMenuBar.DisabledTip(line, afterASelectionTool));
        Assert.False(EditorMenuBar.IsEnabled(line, afterASelectionTool with { HasSelection = false }));
        Assert.Equal(EditorMenuBar.NeedsSelectionReason, EditorMenuBar.OffReason(line, afterASelectionTool with { HasSelection = false }));
    }

    [Fact]
    public void RepeatLast_IsOnWithoutASelection_WhenTheLastToolNeedsOnlyTheSong()
    {
        var line = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat last tool");
        var afterASongTool = NothingRunYet with { LastToolNeeds = ToolNeeds.Song, HasSelection = false };

        Assert.True(EditorMenuBar.IsEnabled(line, afterASongTool));
        Assert.True(EditorTools.IsEnabled(Tool(), afterASongTool));
    }

    [Fact]
    public void TheRunner_SaysWhatTheLastToolNeeds_AndTheWindowPassesItToTheMenu()
    {
        using var folder = new TempFolder("repeatlasttool");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("copies", "2"));
        Assert.Null(runner.LastToolNeeds);

        Assert.True(runner.Run(EditorTools.Registry.ForAction(EditorAction.RepeatSelected)!, Open()).Success);

        Assert.Equal(ToolNeeds.Selection, runner.LastToolNeeds);
        Assert.Contains("toolRunner.LastToolNeeds", AppSource.File("ViewModels", "EditorViewModel.Actions.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void RepeatLast_RunsTheLastToolAgainWithItsSettingsOnTheNewSelection_AsOneUndoStep()
    {
        using var folder = new TempFolder("repeatlasttool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("copies", "2"));
        var repeatSelected = EditorTools.Registry.ForAction(EditorAction.RepeatSelected)!;

        Assert.False(runner.Run(Tool(), screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(runner.Run(repeatSelected, screen).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(3, screen.Score.MasterBars.Count - 1);

        // Bar 4 (the old bar 2, 5 6 7 8) is the new selection; the same two copies go after it.
        screen.Selection.SelectBars(screen.Score, 0, 0, 3, 3);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(runner.Run(Tool(), screen).Success);

        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal([1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d, 5d, 6d, 7d, 8d, 5d, 6d, 7d, 8d], ScoreFacts.AllNotes(screen.Score).Select(note => note.Fret));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    private const string EightBars = "\\title \"T\" . \\track \"A\" :1 1.6 | 2.6 | 3.6 | 4.6 | 5.6 | 6.6 | 7.6 | 8.6 |";

    private static EditorScreen OpenEightBars()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(EightBars), "", SongPlace.New, [], []));
        screen.Selection.Clear();
        return screen;
    }

    // The dialog answers with the settings it opened with, and these over them.
    private static ToolRunner RunnerWith(TempFolder folder, params (string Key, string Text)[] typed) =>
        new(new ToolSettingsStore(folder.Path), request => typed.Aggregate(request.Values, (values, entry) => values.With(entry.Key, entry.Text)));

    /// <summary>Runs the tool on bar 1, clicks bar 3 and repeats.</summary>
    private static EditorScreen RunOnBarOneThenRepeatOnBarThree(string toolId, params (string Key, string Text)[] typed)
    {
        using var folder = new TempFolder("repeatplace");
        var screen = OpenEightBars();
        var runner = RunnerWith(folder, typed);
        var first = runner.Run(EditorTools.Registry.ForId(toolId)!, screen);
        Assert.True(first.Success, first.Message);
        screen.Selection.Clear();
        screen.Cursor.GoToBar(2);

        var repeated = runner.Run(Tool(), screen);

        Assert.True(repeated.Success, repeated.Message);
        Assert.Equal(2, screen.History.UndoSteps);
        return screen;
    }

    [Fact]
    public void Repeat_OfSection_MarksTheCursorsBar_AndLeavesTheFirstMarkerWhereItIs()
    {
        var bars = RunOnBarOneThenRepeatOnBarThree("section", ("name", "Verse")).Score.MasterBars;

        Assert.Equal("Verse", bars[0].Section?.Text);
        Assert.Equal("Verse", bars[2].Section?.Text);
    }

    [Fact]
    public void Repeat_OfJump_WorksOnTheCursorsBar()
    {
        var bars = RunOnBarOneThenRepeatOnBarThree("jump", ("instruction", JumpCheck.Words(Direction.JumpDaCapo))).Score.MasterBars;

        Assert.True(bars[0].Directions?.Has(Direction.JumpDaCapo));
        Assert.True(bars[2].Directions?.Has(Direction.JumpDaCapo));
    }

    [Fact]
    public void Repeat_OfBarline_WorksOnTheCursorsBar()
    {
        var score = RunOnBarOneThenRepeatOnBarThree("barline", ("type", "Double")).Score;

        Assert.True(SetBarlineCommand.IsShownDouble(score, 0));
        Assert.True(SetBarlineCommand.IsShownDouble(score, 2));
    }

    [Fact]
    public void Repeat_OfDeleteBars_TakesAsManyBarsAtTheCursor()
    {
        var score = RunOnBarOneThenRepeatOnBarThree("delete-bars-from-ruler", ("count", "2")).Score;

        // Bars 1 and 2 went first; then bars 3 and 4 of what was left (the old bars 5 and 6).
        Assert.Equal([3d, 4d, 7d, 8d], ScoreFacts.AllNotes(score).Select(note => note.Fret));
    }

    [Fact]
    public void Repeat_OfPickupBar_AsksItsQuestionAgain_AndNoChangesNothing()
    {
        using var folder = new TempFolder("repeatpickup");
        var screen = Open();
        int asked = 0;
        bool answer = true;
        var runner = RunnerWith(folder, ("pickup", "4"));
        runner.Confirm = (_, _, _) =>
        {
            asked++;
            return answer;
        };
        Assert.True(runner.Run(EditorTools.Registry.ForId("pickup-bar")!, screen).Success);
        Assert.True(screen.Undo().Success);
        answer = false;
        var before = EditTestHelper.SavedContent(screen.Score);

        runner.Run(Tool(), screen);

        Assert.Equal(2, asked);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AViewLineAndThePieceDialogOfAPaste_DoNotBecomeTheLastTool()
    {
        using var folder = new TempFolder("repeatview");
        var screen = OpenEightBars();
        var runner = RunnerWith(folder);
        var barline = EditorTools.Registry.ForId("barline")!;
        Assert.True(runner.Run(EditorTools.Registry.ForId("section")!, screen).Success);
        var view = new EditorTool("view-toggle", "View", barline.Group, barline.Key, (_, _) => EditResult.Done([])) { Needs = ToolNeeds.Song };

        runner.Run(view, screen);
        PastePieceChooser.Choose([new DrumPiece("Snare", 38)], runner, screen);

        Assert.Equal("section", runner.Last.Last?.ToolId);
    }

    [Fact]
    public void AfterTheChordBox_NoToolIsLeftToRepeat()
    {
        using var folder = new TempFolder("repeatchordbox");
        var screen = Open();
        var runner = RunnerWith(folder);
        runner.ShowChordBox = state =>
        {
            state.Name = "em";
            state.FillFromNotes();
            return true;
        };
        runner.Last.Record("section", ToolValues.Defaults(SectionTool.Fields));

        Assert.True(runner.Run(EditorTools.Registry.ForAction(EditorAction.ChordBox)!, screen).Success);

        Assert.Null(runner.Last.Last);
    }

    [Fact]
    public void RepeatLast_IsInTheToolsMenuRepeatGroupAndTheRightClickWithCtrl6_AndRefusesWithNothingChangedBeforeAnyToolRan()
    {
        using var folder = new TempFolder("repeatlastmenu");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat last tool");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == RepeatTool.Group).Children!.Single(item => item.Label == "Repeat last tool");

        Assert.Equal("Ctrl+6", barLine.KeyText);
        Assert.Equal("Ctrl+6", line.Shortcut);
        Assert.Equal(EditorAction.RepeatLast, EditorKeys.Find("D6", true, false)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.False(line.Run!().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
