using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class BendInScaleTests
{
    private const string Header = "\\title \"B\" . :4 ";
    private const int ASharp = 10;

    private static ScaleChoice Major(int root) => new(ScaleTable.Find("Major")!, root);

    private static EditorScreen Open(string bar) => new(new EditorSong(TestSongs.FromAlphaTex($"{Header}{bar} |"), "", SongPlace.New, [], []));

    private static Note NoteAt(EditorScreen screen, int beat) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static int[] Heights(Note note) => note.BendPoints?.Select(point => (int)point.Value).ToArray() ?? [];

    private static List<SelectedItem> WholeBar(EditorScreen screen)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return [.. screen.Selection.Items];
    }

    private static List<SelectedItem> FirstBeat() => [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)];

    private static TransposeDiatonicallyCommand ThirdUp(IReadOnlyList<SelectedItem> items) => new(items, Major(ASharp), 2, OutsideDirection.Up);

    private static RemapScaleCommand ToMinor(IReadOnlyList<SelectedItem> items, string scale) =>
        new(items, Major(0), new ScaleChoice(ScaleTable.Find(scale)!, 0), OutOfScaleRule.Nearest, NoteMatch.StepByStep);

    private static HarmonizeCommand ThirdAbove(IReadOnlyList<SelectedItem> items) => new(items, Major(0), HarmonyKind.Third, true, OutsideDirection.Up, false);

    private static void SetCurve(Note note, params (int Tick, int Value)[] points) =>
        NotePerformances.Set(note, new NotePerformance(PitchWheel: [.. points.Select(point => new PitchWheelPoint(point.Tick, point.Value))]));

    private static int[] CurveValues(Note note) => [.. NotePerformances.Get(note)!.Wheel.Select(point => point.Value)];

    // F bent a whole tone to G: A bent a half tone to B flat.
    [Theory]
    [InlineData("1.6{b (0 4)}", 5, "0 4", "0 2")]
    // A bent a half tone to B flat: C bent a whole tone to D.
    [InlineData("5.6{b (0 2)}", 8, "0 2", "0 4")]
    // Pre-bend and release, and bend and release, keep their shape.
    [InlineData("1.6{b (4 0)}", 5, "4 0", "2 0")]
    [InlineData("1.6{b (0 4 0)}", 5, "0 4 4 0", "0 2 2 0")]
    // A quarter tone stays.
    [InlineData("1.6{b (0 1)}", 5, "0 1", "0 1")]
    // So does a bend whose highest point (F sharp) or fretted note (B) is outside the scale.
    [InlineData("1.6{b (0 2)}", 5, "0 2", "0 2")]
    [InlineData("7.6{b (0 2)}", 11, "0 2", "0 2")]
    public void TransposeDiatonically_FitsTheBendToTheScale(string beat, int fret, string before, string after)
    {
        var screen = Open($"{beat} r r r");
        Assert.Equal(before, string.Join(' ', Heights(NoteAt(screen, 0))));

        var result = screen.Apply(ThirdUp(WholeBar(screen)));

        Assert.True(result.Success, result.Message);
        Assert.Equal(fret, (int)NoteAt(screen, 0).Fret);
        Assert.Equal(after, string.Join(' ', Heights(NoteAt(screen, 0))));
    }

    [Fact]
    public void ABendHeldOverATie_KeepsItsShape_AndUndoGivesTheOldBendsBack()
    {
        var screen = Open("1.6{b (0 4)} -.6{b (4 4)} r r");
        var before = EditTestHelper.SavedContent(screen.Score);
        var command = ThirdUp(WholeBar(screen));

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 2], Heights(NoteAt(screen, 0)));
        Assert.Equal([2, 2], Heights(NoteAt(screen, 1)));
        command.Undo(screen.Score);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void RemapScale_KeptFretWithAnotherBend_IsAChange_AlsoForTheHeldNote()
    {
        // D bent to E, C major to C minor: the fret stays and the bend goes to E flat.
        var screen = Open("5.5{b (0 4)} -.5{b (4 4)} r r");
        var before = EditTestHelper.SavedContent(screen.Score);
        var command = ToMinor(FirstBeat(), "Natural Minor");
        Assert.Equal(1, command.Preview(screen.Score).Changing);

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, (int)NoteAt(screen, 0).Fret);
        Assert.Equal([0, 2], Heights(NoteAt(screen, 0)));
        Assert.Equal([2, 2], Heights(NoteAt(screen, 1)));
        command.Undo(screen.Score);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void RemapPitches_FitsTheBendByTheTableOfSingleNotes()
    {
        var screen = Open("5.5{b (0 4)} r r r");
        Assert.True(PitchRemap.TryParse("E>D#", out var table, out string error), error);

        var result = screen.Apply(new RemapPitchesCommand(WholeBar(screen), table));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 2], Heights(NoteAt(screen, 0)));
    }

    [Fact]
    public void ABendPastTheTrackLimit_SkipsAndNamesTheBeat()
    {
        // A bent to B, to harmonic minor: A flat bent to B would be 1 1/2 tones, and a guitar's limit is 1 tone.
        var screen = Open("5.6{b (0 4)} r r r");

        var result = screen.Apply(ToMinor(WholeBar(screen), "Harmonic Minor"));

        Assert.False(result.Success);
        Assert.Contains("bar 1", result.Message);
        Assert.Equal(5, (int)NoteAt(screen, 0).Fret);
        Assert.Equal([0, 4], Heights(NoteAt(screen, 0)));
    }

    [Fact]
    public void ABendThatWouldGoBelowTheNote_Stays()
    {
        // D bent to E, and the table makes C of E: under the D that stays.
        var screen = Open("5.5{b (0 4)} r r r");
        Assert.True(PitchRemap.TryParse("E>C", out var table, out string error), error);

        var result = screen.Apply(new RemapPitchesCommand(WholeBar(screen), table));

        Assert.False(result.Success);
        Assert.Equal([0, 4], Heights(NoteAt(screen, 0)));
    }

    [Fact]
    public void ACurveBelowTheNote_Stays()
    {
        var screen = Open("1.6 r r r");
        SetCurve(NoteAt(screen, 0), (0, 0), (960, -1024));

        var result = screen.Apply(ThirdUp(WholeBar(screen)));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, -1024], CurveValues(NoteAt(screen, 0)));
    }

    [Fact]
    public void AChromaticTranspose_KeepsEveryBend()
    {
        var screen = Open("1.6{b (0 4)} r r r");

        var result = screen.Apply(new TransposeNotesCommand(WholeBar(screen), 4));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 4], Heights(NoteAt(screen, 0)));
    }

    [Fact]
    public void AnExactCurve_IsFittedToTheScale_AndUndoGivesItBack()
    {
        var screen = Open("1.6 r r r");
        SetCurve(NoteAt(screen, 0), (0, 0), (480, 1024), (960, 1024));
        var command = ThirdUp(WholeBar(screen));

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 512, 512], CurveValues(NoteAt(screen, 0)));
        command.Undo(screen.Score);
        Assert.Equal([0, 1024, 1024], CurveValues(NoteAt(screen, 0)));
    }

    [Fact]
    public void AVibratoCurve_Stays()
    {
        var screen = Open("1.6 r r r");
        SetCurve(NoteAt(screen, 0), (0, 0), (120, 1024), (240, 0), (360, 1024), (480, 0));

        var result = screen.Apply(ThirdUp(WholeBar(screen)));

        Assert.True(result.Success, result.Message);
        Assert.Equal([0, 1024, 0, 1024, 0], CurveValues(NoteAt(screen, 0)));
    }

    [Fact]
    public void Harmonize_CopiesAnEqualBend_AndSkipsAndNamesAnother()
    {
        // F bent to G has its third A bent to B; C bent to D would need E bent a half tone.
        var screen = Open("8.5{b (0 4)} 3.5{b (0 4)} r r");
        var before = EditTestHelper.SavedContent(screen.Score);
        var command = ThirdAbove(WholeBar(screen));

        var result = screen.Apply(command);

        Assert.True(result.Success, result.Message);
        var voice = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0];
        Assert.Equal(2, voice.Beats[0].Notes.Count);
        Assert.All(voice.Beats[0].Notes, note => Assert.Equal([0, 4], Heights(note)));
        Assert.Single(voice.Beats[1].Notes);
        Assert.Contains("needs a track of its own", result.Message);
        Assert.Contains("beat 2", result.Message);
        command.Undo(screen.Score);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Harmonize_CopiesAnEqualExactCurve_AndSkipsAnother()
    {
        var screen = Open("8.5 3.5 r r");
        SetCurve(NoteAt(screen, 0), (0, 0), (960, 1024));
        SetCurve(NoteAt(screen, 1), (0, 0), (960, 1024));

        var result = screen.Apply(ThirdAbove(WholeBar(screen)));

        Assert.True(result.Success, result.Message);
        var voice = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0];
        Assert.Equal(2, voice.Beats[0].Notes.Count);
        Assert.All(voice.Beats[0].Notes, note => Assert.Equal([0, 1024], CurveValues(note)));
        Assert.Single(voice.Beats[1].Notes);
        Assert.Contains("needs a track of its own", result.Message);
    }
}
