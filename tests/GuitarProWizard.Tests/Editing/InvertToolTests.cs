using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class InvertToolTests
{
    // Standard tuning: E3 D3 C3 B2 in the first bar, then the same again.
    private const string Descending = "\\title \"R\" . :4 12.6 10.6 8.6 7.6 | 12.6 10.6 8.6 7.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.InvertIntervals)!;

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnTheFirstSelectedNoteChromatic_AndEveryDefaultIsGood()
    {
        Assert.All(InvertTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("First selected note", defaults.Text("axis"));
        Assert.Equal("Chromatic", defaults.Text("mode"));
    }

    [Fact]
    public void Run_MirrorsAroundTheFirstSelectedNoteInOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open(Descending);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("3 notes change pitch.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([52, 54, 56, 57], PitchesOfBar(screen, 0));
        Assert.Equal([52, 50, 48, 47], PitchesOfBar(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([52, 50, 48, 47], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Run_UsesATypedPitchAndScaleSteps()
    {
        var screen = Open(Descending);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields).With("axis", "Typed pitch").With("axisPitch", "E3").With("mode", "Diatonic").With("root", "C");

        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal([52, 53, 55, 57], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Tool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftI_OkInvertsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("inverttool");
        var screen = Open(Descending);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Invert Intervals...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Melodic").Children!.Single(item => item.Label == "Invert Intervals...");

        Assert.Equal("Ctrl+Shift+I", barLine.KeyText);
        Assert.Equal(EditorAction.InvertIntervals, EditorKeys.Find("I", true, true)!.Action);
        Assert.Equal(EditorAction.InvertSelection, EditorKeys.Find("I", true, false)!.Action);
        Assert.Equal("Ctrl+Shift+I", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([52, 50, 48, 47], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([52, 54, 56, 57], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
