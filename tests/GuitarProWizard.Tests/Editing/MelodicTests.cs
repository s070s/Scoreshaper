using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class MelodicTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar, then C3 B2 A2 G2.
    private const string InC = "\\title \"R\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Bar BarOf(EditorScreen screen, int bar) => screen.Score.Tracks[0].Staves[0].Bars[bar];

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        BarOf(screen, bar).Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static Duration[] LengthsOfBar(EditorScreen screen, int bar) => BarOf(screen, bar).Voices[0].Beats.Select(beat => beat.Duration).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static ScaleChoice CMajor() => new(ScaleTable.Find("Major")!, 0);

    [Fact]
    public void Invert_Chromatic_MirrorsEveryPitchAroundTheAxis_KeepsTheRhythm_AndUndoPutsTheNotesBack()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var lengths = LengthsOfBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal([61, 59, 57, 56], PitchesOfBar(screen, 0));
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 1));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_Diatonic_MirrorsByScaleStepsAroundTheAxis()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);

        // E3 is the axis in C major: G2 is five scale steps below it, so it goes five steps above (C4).
        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal([60, 59, 57, 55], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_Diatonic_NotesAndAxisOutsideTheScaleFirstMoveInTheStatedDirection()
    {
        // G#2 is outside C major: up it snaps to A2 (45), down to G2 (43). The axis E3 (52) is in the scale.
        var screen = Open("\\title \"R\" . :4 4.6 4.6 4.6 4.6 |");
        SelectBar(screen, 0);

        Assert.True(screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Up)).Success);
        Assert.Equal([59, 59, 59, 59], PitchesOfBar(screen, 0));

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, CMajor(), OutsideDirection.Down)).Success);
        Assert.Equal([60, 60, 60, 60], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Invert_ChordsInvertNoteByNote()
    {
        var screen = Open("\\title \"R\" . :4 (3.6 5.5) 0.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 52, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        var chord = BarOf(screen, 0).Voices[0].Beats[0].Notes.Select(note => (int)note.RealValue).Order().ToArray();
        Assert.Equal([54, 61], chord);
        Assert.Equal([64, 64, 64], BarOf(screen, 0).Voices[0].Beats.Skip(1).Select(beat => (int)beat.Notes[0].RealValue).ToArray());
    }

    [Fact]
    public void Reverse_WritesThePitchesBackwardsOntoTheSameRhythm_InOneUndoStep_AndUndoPutsTheNotesBack()
    {
        var screen = Open("\\title \"R\" . :4 3.6 :8 5.6 7.6 :4 8.6 :8 0.6 0.6 |");
        SelectBar(screen, 0);
        var lengths = LengthsOfBar(screen, 0);

        var result = Tool(EditorAction.ReversePitchOnly).Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 40, 48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal(lengths, LengthsOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43, 45, 47, 48, 40, 40], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Reverse_ChordsMoveAsUnits_AndBeatsWithADifferentNoteCountKeepTheirPitches()
    {
        // Beats 1 and 3 are chords of two notes and swap; beat 2 is its own mirror (the pitches stay).
        var screen = Open("\\title \"R\" . :4 (3.6 5.5) 5.6 (0.6 2.5) |");
        SelectBar(screen, 0);
        Assert.True(screen.Apply(new ReversePitchesCommand(screen.Selection.Items)).Success);
        var beats = BarOf(screen, 0).Voices[0].Beats;
        Assert.Equal([[40, 47], [45], [43, 50]], beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray()).ToArray());

        // A chord against a single note: neither changes, the rest of the selection still reverses.
        var other = Open("\\title \"R\" . :4 (3.6 5.5) 5.6 7.6 0.6 |");
        SelectBar(other, 0);
        Assert.True(other.Apply(new ReversePitchesCommand(other.Selection.Items)).Success);
        Assert.Equal([[43, 50], [47], [45], [40]], BarOf(other, 0).Voices[0].Beats.Select(beat => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray()).ToArray());
    }

    [Fact]
    public void Reverse_IsInTheToolsMenuAndTheRightClickWithCtrlShiftY()
    {
        using var folder = new TempFolder("reversepitch");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Reverse Pitch Only");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Melodic").Children!.Single(item => item.Label == "Reverse Pitch Only");

        Assert.Equal("Ctrl+Shift+Y", barLine.KeyText);
        Assert.Equal(EditorAction.ReversePitchOnly, EditorKeys.Find("Y", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+Y", line.Shortcut);

        Assert.True(line.Run!().Success);
        Assert.Equal([48, 47, 45, 43], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Invert_SkipsAndNamesTheBeatWithAnUnplayableNote_AndStillMovesTheOthers()
    {
        // Axis 44: E2 (40) goes to 48, B3... A beat at 50 would go to 38, below the lowest string.
        var screen = Open("\\title \"R\" . :4 0.6 10.6 0.6 0.6 |");
        SelectBar(screen, 0);

        var result = screen.Apply(new InvertIntervalsCommand(screen.Selection.Items, 44, null, OutsideDirection.Up));

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1 beat 2.", result.Message);
        Assert.Equal([48, 50, 48, 48], PitchesOfBar(screen, 0));
    }
}
