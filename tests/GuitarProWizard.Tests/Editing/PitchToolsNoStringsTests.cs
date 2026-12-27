using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R3-D04-002: the pitch tools write the notes of tracks without strings (piano, strings, flute); drum hits stay.</summary>
public class PitchToolsNoStringsTests
{
    private const string Piano = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 C4 E4 G4 C5 |";
    private const string Chords = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 (C4 E4) G4 r r |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";

    private static readonly ScaleChoice CMajor = new(ScaleTable.Find("Major")!, 0);
    private static readonly ScaleChoice CMinor = new(ScaleTable.Find("Natural Minor")!, 0);

    private static SelectedItem[] FourBeats(int staff = 0) => [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, staff, 0, 0, beat), null))];

    private static IEditCommand Command(string tool, SelectedItem[] items) => tool switch
    {
        "transpose" => new TransposeNotesCommand(items, 2),
        "scale" => new RemapScaleCommand(items, CMajor, CMinor, OutOfScaleRule.Nearest, NoteMatch.StepByStep),
        "diatonic" => new TransposeDiatonicallyCommand(items, CMajor, 2, OutsideDirection.Up),
        "mirror" => new InvertIntervalsCommand(items, 60, null, OutsideDirection.Up),
        "reverse" => new ReversePitchesCommand(items),
        "rotate" => new RotatePitchesCommand(items, 1),
        _ => new RemapPitchesCommand(items, Table("E4>F4")),
    };

    private static PitchRemap Table(string rules)
    {
        Assert.True(PitchRemap.TryParse(rules, out var table, out string error), error);
        return table!;
    }

    private static string Pitches(Score score, int staff = 0) => string.Join(" ", score.Tracks[0].Staves[staff].Bars[0].Voices[0].Beats
        .Select(beat => beat.Notes.Count == 0 ? "-" : string.Join("+", beat.Notes.Select(note => (int)note.RealValue).Order())));

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static string Preview(EditorAction action, EditorScreen screen, params (string Key, string Value)[] changes)
    {
        var tool = EditorTools.Registry.ForAction(action)!;
        var values = changes.Aggregate(ToolValues.Defaults(tool.Fields), (current, change) => current.With(change.Key, change.Value));
        return tool.Preview!(screen, values);
    }

    [Theory]
    [InlineData("transpose", "62 66 69 74")]
    [InlineData("scale", "60 63 67 72")]
    [InlineData("diatonic", "64 67 71 76")]
    [InlineData("mirror", "60 56 53 48")]
    [InlineData("reverse", "72 67 64 60")]
    [InlineData("rotate", "72 60 64 67")]
    [InlineData("table", "60 65 67 72")]
    public void APitchTool_OnAPiano_WritesThePitches_KeptBySavingAndTakenBackByOneUndo(string tool, string expected)
    {
        var score = TestSongs.FromAlphaTex(Piano);

        EditTestHelper.AssertUndoAndRedo(score, Command(tool, FourBeats()));
        var result = Command(tool, FourBeats()).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(expected, Pitches(score));
        Assert.Equal(expected, Pitches(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Transpose_OnBothStavesOfAPiano_MovesBoth_AndUndoGivesTheSameBytes()
    {
        var screen = LowerStaffSongs.OpenPiano();
        SelectedItem[] items = [.. FourBeats(), .. FourBeats(staff: 1)];
        string upper = Pitches(screen.Score);
        string lower = Pitches(screen.Score, staff: 1);

        EditTestHelper.AssertUndoAndRedo(screen.Score, new TransposeNotesCommand(items, 12));
        Assert.True(new TransposeNotesCommand(items, 12).Apply(screen.Score).Success);

        Assert.NotEqual(upper, Pitches(screen.Score));
        Assert.NotEqual(lower, Pitches(screen.Score, staff: 1));
    }

    [Fact]
    public void Randomize_OnAPiano_GivesNewPitches_AndItsWindowCountsThem()
    {
        var screen = Open(Piano);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var tool = EditorTools.Registry.ForAction(EditorAction.Randomize)!;
        var values = ToolValues.Defaults(tool.Fields).With("velocityOn", "false").With("pitchOn", "true");
        int[] before = [60, 64, 67, 72];

        string preview = tool.Preview!(screen, values);
        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        int changed = Pitches(screen.Score).Split(' ').Select(int.Parse).Zip(before).Count(pair => pair.First != pair.Second);
        Assert.StartsWith($"{changed} note", preview);
    }

    [Theory]
    [InlineData("reverse")]
    [InlineData("rotate")]
    public void ReverseAndRotate_OnAPiano_WithChordsOfDifferentSize_HandTheChordsRound(string tool)
    {
        var score = TestSongs.FromAlphaTex(Chords);
        SelectedItem[] items = [.. FourBeats().Take(2)];

        EditTestHelper.AssertUndoAndRedo(score, Command(tool, items));
        var result = Command(tool, items).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("67 60+64 - -", Pitches(score));
        Assert.Equal("67 60+64 - -", Pitches(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void Harmonize_OnAPiano_AddsTheThirds_AndHoldsTheThirdOfATiedNote()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Piano\" \\instrument piano :4 C4 C4{t} G4 C5 |");
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].IsTieDestination);
        HarmonizeCommand Thirds() => new(FourBeats(), CMajor, HarmonyKind.Third, true, OutsideDirection.Up, false);

        EditTestHelper.AssertUndoAndRedo(score, Thirds());
        var result = Thirds().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("60+64 60+64 67+71 72+76", Pitches(score));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal("60+64 60+64 67+71 72+76", Pitches(reopened));
        Assert.All(reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes, note => Assert.True(note.IsTieDestination));
    }

    [Fact]
    public void Transpose_MovesAWholeTie_AndSkipsAHalfOfOne()
    {
        const string Tied = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 C4 C4{t} E4 G4 |";
        var score = TestSongs.FromAlphaTex(Tied);

        EditTestHelper.AssertUndoAndRedo(score, new TransposeNotesCommand(FourBeats(), 2));
        var half = new TransposeNotesCommand([FourBeats()[0], FourBeats()[2]], 2).Apply(score);

        Assert.Equal("Skipped 1 beat with a tied note: bar 1, beat 1. Untie them first (L). Or select every note of the tie.", half.Message);
        Assert.Equal("60 60 66 67", Pitches(score));
    }

    [Fact]
    public void AUnisonOfAChord_MovesTogether_ButTwoDifferentNotesNeverBecomeEqual()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Piano\" \\instrument piano :4 (C4 C4 E4) r r r |");
        SelectedItem[] chord = [FourBeats()[0]];
        Assert.Equal("60+60+64 - - -", Pitches(score));

        EditTestHelper.AssertUndoAndRedo(score, new TransposeNotesCommand(chord, 2));
        EditTestHelper.AssertUndoAndRedo(score, new SetNotePitchCommand(chord, null, 5));
        Assert.True(new TransposeNotesCommand(chord, 2).Apply(score).Success);
        Assert.Equal("62+62+66 - - -", Pitches(score));

        var onto = new RemapPitchesCommand(chord, Table("D4>F#4")).Apply(score);
        Assert.False(onto.Success);
        Assert.Equal(
            "Skipped 1 beat where two notes would get the same pitch: bar 1, beat 1. A track without strings has each pitch once in a chord: choose another setting, or select only one of the two notes.",
            onto.Message);
        Assert.Equal("62+62+66 - - -", Pitches(score));
    }

    [Fact]
    public void ADrumHit_IsStillSkipped_AndTheWindowSaysSo()
    {
        var screen = Open(Drums);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        const string Skipped = "Skipped 4 beats on a drum track:";

        Assert.StartsWith("0 notes move 1 semitone up. " + Skipped, Preview(EditorAction.Transpose, screen));
        // The first hit is the mirror's axis, so it keeps its value and is not a skipped beat.
        Assert.Contains("Skipped 3 beats on a drum track:", Preview(EditorAction.InvertIntervals, screen));
        Assert.StartsWith("0 beats get a third above. " + Skipped, Preview(EditorAction.Harmonize, screen));
        var result = new TransposeNotesCommand(screen.Selection.Items, 1).Apply(screen.Score);
        Assert.False(result.Success);
        Assert.StartsWith(Skipped, result.Message);
    }

    [Fact]
    public void TheWindow_OnAGuitar_CountsOnlyTheNotesThatCanBePlayed()
    {
        var screen = Open("\\title \"T\" . :4 0.6 5.6 5.6 5.6 |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);

        string preview = Preview(EditorAction.Transpose, screen, ("semitones", "-1"));

        Assert.StartsWith("3 notes move 1 semitone down. Skipped 1 beat with a note that cannot be played there: bar 1, beat 1.", preview);
    }
}
