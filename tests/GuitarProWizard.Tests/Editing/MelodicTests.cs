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
