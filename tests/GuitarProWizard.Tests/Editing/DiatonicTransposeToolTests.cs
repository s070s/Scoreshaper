using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class DiatonicTransposeToolTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar (the notes of C major, so the song key is C), then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.TransposeDiatonically)!;

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnAThirdUpInTheSongKeyMajor_AndEveryDefaultIsGood()
    {
        Assert.All(DiatonicTransposeTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal(2, defaults.Int("steps"));
        Assert.Equal("Song key", defaults.Text("scale"));
        Assert.Equal("Song key", defaults.Text("root"));
    }

    [Fact]
    public void Run_MovesAThirdUpInTheSongKeyInOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("4 notes change pitch.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([47, 48, 50, 52], PitchesOfBar(screen, 0));
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_UsesTheChosenStepsScaleRootAndDirection()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        // A natural minor, one step down: G2 > F2, A2 > G2, B2 > A2, C3 > B2.
        var values = ToolValues.Defaults(Tool().Fields).With("steps", "-1").With("scale", "Natural Minor").With("root", "A");

        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal([41, 43, 45, 47], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void SongKey_InASongWrittenInAMinor_IsRootedOnA()
    {
        var screen = Open(InC);
        Assert.Equal((0, "Major"), (DiatonicStep.SongRoot(screen.Score), DiatonicStep.SongScaleOf(screen.Score).Scale.Name));
        screen.Score.MasterBars[0].KeySignatureType = KeySignatureType.Minor;
        SelectBar(screen, 0);
        // The default scale "Song key" is A natural minor here; one step down: the same as choosing Natural Minor on the root A.
        var values = ToolValues.Defaults(Tool().Fields).With("steps", "-1");

        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal((9, "Natural Minor"), (DiatonicStep.SongRoot(screen.Score), DiatonicStep.SongScaleOf(screen.Score).Scale.Name));
        Assert.Equal([41, 43, 45, 47], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Tool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftT_OkMovesAndCancelChangesNothing()
    {
        using var folder = new TempFolder("diatonictranspose");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Transpose diatonically...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Pitch").Children!.Single(item => item.Label == "Transpose diatonically...");

        Assert.Equal("Ctrl+Shift+T", barLine.KeyText);
        Assert.Equal(EditorAction.TransposeDiatonically, EditorKeys.Find("T", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+T", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([47, 48, 50, 52], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Run_NamesTheBeatsItSkipped()
    {
        // E2 two steps down is C2, below the lowest string: that beat stays, the A2 beat still moves to F2.
        var screen = Open("\\title \"R\" . :4 0.6 5.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("steps", "-2").With("root", "C"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 3 beats with a note that cannot be played there: bar 1 beat 1, bar 1 beat 3, bar 1 beat 4. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Equal([40, 41, 40, 40], PitchesOfBar(screen, 0));
    }
}
