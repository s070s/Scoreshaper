using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class HarmonizeTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar (C major), then C3 B2 A2 G2.
    private const string InC = "\\title \"H\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const string WithChord = "\\title \"H\" . :4 (0.6 2.5 2.4) 3.6 5.6 7.6 |";
    private const int C4 = 60;
    private const int D4 = 62;
    private const int B4 = 71;

    private static ScaleChoice CMajor() => new(ScaleTable.Find("Major")!, 0);

    private static IReadOnlyList<int> Added(int pitch, HarmonyKind kind, bool above = true) => Harmonize.Added(pitch, CMajor(), kind, above, OutsideDirection.Up);

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] PitchesOf(Beat beat) => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray();

    private static EditResult Run(EditorScreen screen, HarmonyKind kind, bool above = true, bool rebuild = false)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen.Apply(new HarmonizeCommand(screen.Selection.Items, CMajor(), kind, above, OutsideDirection.Up, rebuild));
    }

    [Fact]
    public void InAPentatonicScale_ThirdsAreRealThirds_AndChordsStackThem()
    {
        var pentatonic = new ScaleChoice(ScaleTable.Find("Major Pentatonic")!, 0);
        int[] notes = [60, 62, 64, 67, 69];

        // C>E and E>G are real thirds; D, G and A have none in C D E G A, so the nearest note to a third, the wider on a tie (D>G, G>C).
        Assert.Equal([64, 67, 67, 72, 72], notes.Select(pitch => Harmonize.Added(pitch, pentatonic, HarmonyKind.Third, true, OutsideDirection.Up)[0]));
        Assert.Equal([57], Harmonize.Added(60, pentatonic, HarmonyKind.Third, false, OutsideDirection.Up));
        Assert.Equal([64, 67], Harmonize.Added(60, pentatonic, HarmonyKind.Triad, true, OutsideDirection.Up));
        // A seven-note scale keeps counting scale steps.
        Assert.Equal([65], Added(C4, HarmonyKind.Fourth));
    }

    [Fact]
    public void EveryDyadAbove_FromC4InCMajor_IsTheDiatonicInterval()
    {
        Assert.Equal([64], Added(C4, HarmonyKind.Third));
        Assert.Equal([65], Added(C4, HarmonyKind.Fourth));
        Assert.Equal([67], Added(C4, HarmonyKind.Fifth));
        Assert.Equal([69], Added(C4, HarmonyKind.Sixth));
        Assert.Equal([72], Added(C4, HarmonyKind.Octave));
        // From D4 the third is minor: F4.
        Assert.Equal([65], Added(D4, HarmonyKind.Third));
    }

    [Fact]
    public void EveryDyadBelow_FromC4InCMajor_IsTheDiatonicInterval()
    {
        Assert.Equal([57], Added(C4, HarmonyKind.Third, above: false));
        Assert.Equal([55], Added(C4, HarmonyKind.Fourth, above: false));
        Assert.Equal([53], Added(C4, HarmonyKind.Fifth, above: false));
        Assert.Equal([52], Added(C4, HarmonyKind.Sixth, above: false));
        Assert.Equal([48], Added(C4, HarmonyKind.Octave, above: false));
    }

    [Fact]
    public void TriadAndSeventh_AreBuiltInTheKeyOnEveryDegree()
    {
        Assert.Equal([64, 67], Added(C4, HarmonyKind.Triad));
        Assert.Equal([64, 67, 71], Added(C4, HarmonyKind.Seventh));
        Assert.Equal([65, 69], Added(D4, HarmonyKind.Triad));
        Assert.Equal([65, 69, 72], Added(D4, HarmonyKind.Seventh));
        // B4 gives the diminished triad B D F and the half-diminished seventh chord B D F A.
        Assert.Equal([74, 77], Added(B4, HarmonyKind.Triad));
        Assert.Equal([74, 77, 81], Added(B4, HarmonyKind.Seventh));
        // A chord ignores the direction: it is always built above the note.
        Assert.Equal([64, 67], Added(C4, HarmonyKind.Triad, above: false));
    }

    [Fact]
    public void ANoteOutsideTheScale_FirstMovesInTheStatedDirection_ThenTheStepsAreCounted()
    {
        var scale = CMajor();
        // C#4 up to D4, then a third above is F4; C#4 down to C4, then E4.
        Assert.Equal([65], Harmonize.Added(61, scale, HarmonyKind.Third, true, OutsideDirection.Up));
        Assert.Equal([64], Harmonize.Added(61, scale, HarmonyKind.Third, true, OutsideDirection.Down));
    }

    private const string HalfStepDown = "\\title \"H\" . \\track \"G\" \\tuning Eb4 Bb3 Gb3 Db3 Ab2 Eb2 ";

    private static ScaleChoice Major(int root) => new(ScaleTable.Find("Major")!, root);

    private static EditResult ThirdAbove(EditorScreen screen, int beat, ScaleChoice scale)
    {
        screen.Selection.SelectNotes([.. BeatOf(screen, 0, beat).Notes]);
        return screen.Apply(new HarmonizeCommand(screen.Selection.Items, scale, HarmonyKind.Third, true, OutsideDirection.Up, false));
    }

    /// <summary>The string as Guitar Pro numbers it (1 = the highest) and the fret of each note.</summary>
    private static List<(int String, int Fret)> Places(Beat beat) =>
        [.. beat.Notes.Select(note => (6 - (int)note.String + 1, (int)note.Fret)).Order()];

    [Theory]
    // The hand is at fret 10 before both: the old choice was fret 14 beside 7, and fret 11 beside 3.
    [InlineData(HalfStepDown + ":4 10.1 7.2 r r |", 1, 5, 2, 7)]
    [InlineData("\\title \"H\" . :4 10.1 3.2 r r |", 7, 2, 2, 3)]
    public void TheNewNoteStaysWithinReachOfTheOldOne(string song, int root, int newFret, int oldString, int oldFret)
    {
        var screen = Open(song);

        var result = ThirdAbove(screen, 1, Major(root));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1, newFret), (oldString, oldFret)], Places(BeatOf(screen, 0, 1)));
    }

    [Fact]
    public void ANoteOnTheHighestString_GoesToAnotherOne_SoThatOneHandReachesBoth()
    {
        var screen = Open("\\title \"H\" . :4 5.1 r r r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = ThirdAbove(screen, 0, CMajor());

        Assert.True(result.Success, result.Message);
        var places = Places(BeatOf(screen, 0, 0));
        Assert.Equal([69, 72], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.True(places.Max(place => place.Fret) - places.Min(place => place.Fret) <= 5);
        Assert.Contains("1 note went to another string so that one hand can reach the chord.", result.Message, StringComparison.Ordinal);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATiedNoteStaysOnItsString_AndItsBarIsNamed()
    {
        var screen = Open("\\title \"H\" . :4 5.1 -.1 r r |");

        var result = ThirdAbove(screen, 1, CMajor());

        Assert.True(result.Success, result.Message);
        Assert.Contains((1, 5), Places(BeatOf(screen, 0, 1)));
        Assert.Contains("One hand cannot reach the chord in bar 1.", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Command_AddsTheThirdAboveEveryNote_KeepsTheNotesAndTheRhythm_AndOneUndoRestoresTheSong()
    {
        var screen = Open(InC);
        var before = EditTestHelper.SavedContent(screen.Score);
        var durations = Enumerable.Range(0, 4).Select(beat => BeatOf(screen, 0, beat).Duration).ToArray();

        var result = Run(screen, HarmonyKind.Third);

        Assert.True(result.Success, result.Message);
        Assert.Equal([43, 47], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal([45, 48], PitchesOf(BeatOf(screen, 0, 1)));
        Assert.Equal([47, 50], PitchesOf(BeatOf(screen, 0, 2)));
        Assert.Equal([48, 52], PitchesOf(BeatOf(screen, 0, 3)));
        Assert.Equal(durations, Enumerable.Range(0, 4).Select(beat => BeatOf(screen, 0, beat).Duration));
        var kept = BeatOf(screen, 0, 0).GetNoteOnString(1)!;
        Assert.Equal(3, kept.Fret);
        Assert.Single(BeatOf(screen, 1, 0).Notes);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void Command_BuildsTheSeventhChordAboveTheNote_OrADyadBelow()
    {
        // C4 on the G string; its seventh chord in C major is C E G B.
        var screen = Open("\\title \"H\" . :4 5.3 5.3 5.3 5.3 |");
        Assert.True(Run(screen, HarmonyKind.Seventh).Success);
        Assert.Equal([60, 64, 67, 71], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal(4, BeatOf(screen, 0, 0).Notes.Select(note => note.String).Distinct().Count());

        // C4 on the G string; a fifth below is F3.
        var below = Open("\\title \"H\" . :4 5.3 5.3 5.3 5.3 |");
        Assert.True(Run(below, HarmonyKind.Fifth, above: false).Success);
        Assert.Equal([53, 60], PitchesOf(BeatOf(below, 0, 0)));
    }

    [Fact]
    public void ABeatThatIsAlreadyAChord_IsLeftByDefault_AndRebuiltFromItsHighestNoteOnRequest()
    {
        var left = Open(WithChord);
        var chord = PitchesOf(BeatOf(left, 0, 0));
        var result = Run(left, HarmonyKind.Third);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Left 1 beat that is already a chord.", result.Message);
        Assert.Equal(chord, PitchesOf(BeatOf(left, 0, 0)));
        Assert.Equal([43, 47], PitchesOf(BeatOf(left, 0, 1)));

        var rebuilt = Open(WithChord);
        var before = EditTestHelper.SavedContent(rebuilt.Score);
        Assert.True(Run(rebuilt, HarmonyKind.Third, rebuild: true).Success);
        // The chord E2 B2 E3 keeps its highest note E3 (52) and gets G3 (55).
        Assert.Equal([52, 55], PitchesOf(BeatOf(rebuilt, 0, 0)));

        Assert.True(rebuilt.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(rebuilt.Score)));
    }

    [Fact]
    public void ABeatWithNoPlayableHarmonyNote_IsSkippedAndListed_AndANoteSelectionOnlyChangesItsBeat()
    {
        // E6 on the highest string at fret 24: a third above it would be at fret 27.
        var screen = Open("\\title \"H\" . :4 24.1 3.6 5.6 7.6 |");

        var result = Run(screen, HarmonyKind.Third);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose a smaller step or another octave, or a track whose strings reach that pitch.", result.Message);
        Assert.Single(BeatOf(screen, 0, 0).Notes);
        Assert.Equal([45, 48], PitchesOf(BeatOf(screen, 0, 2)));

        var single = Open(InC);
        single.Selection.SelectNote(BeatOf(single, 0, 1).Notes[0]);
        Assert.True(single.Apply(new HarmonizeCommand(single.Selection.Items, CMajor(), HarmonyKind.Third, true, OutsideDirection.Up, false)).Success);
        Assert.Single(BeatOf(single, 0, 0).Notes);
        Assert.Equal([45, 48], PitchesOf(BeatOf(single, 0, 1)));
    }

    [Fact]
    public void Command_RefusesAnEmptySelection_AndALoneChordSelectionThatIsLeft()
    {
        var screen = Open(WithChord);
        Assert.Equal("Nothing is selected.", screen.Apply(new HarmonizeCommand([], CMajor(), HarmonyKind.Third, true, OutsideDirection.Up, false)).Message);

        screen.Selection.SelectBeat(BeatOf(screen, 0, 0));
        var result = screen.Apply(new HarmonizeCommand(screen.Selection.Items, CMajor(), HarmonyKind.Third, true, OutsideDirection.Up, false));
        Assert.False(result.Success);
        Assert.Equal("Left 1 beat that is already a chord.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void MutedHits_GetNoHarmony_AndAreNotCounted()
    {
        var screen = Open("\\title \"H\" . :4 5.4 x.4 x.4 7.4 |");
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        Assert.Equal("2 beats get a third above in C/Am.", HarmonizeTool.Preview(screen, ToolValues.Defaults(HarmonizeTool.Fields)));

        Assert.True(Run(screen, HarmonyKind.Third).Success);

        Assert.Equal([2, 1, 1, 2], Enumerable.Range(0, 4).Select(beat => BeatOf(screen, 0, beat).Notes.Count));
        Assert.True(BeatOf(screen, 0, 1).Notes[0].IsDead);
    }

    [Fact]
    public void OnlyMutedHits_AreRefusedWithAPlainSentence_AndARebuiltChordIgnoresItsMutedNote()
    {
        const string Sentence = "The selected notes are muted hits (x): they have no pitch to harmonize.";
        var muted = Open("\\title \"H\" . :4 x.4 x.4 x.4 x.4 |");
        muted.Selection.SelectBars(muted.Score, 0, 0, 0, 0);
        Assert.Equal(Sentence, HarmonizeTool.Preview(muted, ToolValues.Defaults(HarmonizeTool.Fields)));
        Assert.Equal(Sentence, Run(muted, HarmonyKind.Third).Message);

        var chord = Open("\\title \"H\" . :4 (5.4 x.2) r r r |");
        Assert.True(Run(chord, HarmonyKind.Third, rebuild: true).Success);
        Assert.Equal([55, 59], PitchesOf(BeatOf(chord, 0, 0)));
        Assert.DoesNotContain(BeatOf(chord, 0, 0).Notes, note => note.IsDead);
    }

    [Theory]
    // The scale notes of A minor pentatonic from A3 are 57 60 62 64 67.
    [InlineData(HarmonyKind.Fourth, true, new[] { 62, 64, 67, 69, 72 })]
    [InlineData(HarmonyKind.Fifth, true, new[] { 64, 67, 69, 72, 74 })]
    [InlineData(HarmonyKind.Sixth, true, new[] { 67, 69, 72, 72, 76 })]
    [InlineData(HarmonyKind.Fourth, false, new[] { 52, 55, 57, 60, 62 })]
    [InlineData(HarmonyKind.Fifth, false, new[] { 50, 52, 55, 57, 60 })]
    [InlineData(HarmonyKind.Sixth, false, new[] { 48, 52, 52, 55, 57 })]
    public void InAPentatonicScale_TheOtherIntervalsAreTheScaleNoteNearestTheirRealSize(HarmonyKind kind, bool above, int[] expected)
    {
        var pentatonic = new ScaleChoice(ScaleTable.Find("Minor Pentatonic")!, 9);
        int[] notes = [57, 60, 62, 64, 67];

        Assert.Equal(expected, notes.Select(pitch => Harmonize.Added(pitch, pentatonic, kind, above, OutsideDirection.Up)[0]));
    }

    [Fact]
    public void InAScaleOfMoreThanSevenNotes_IntervalsAreRealToo()
    {
        var eightNotes = new ScaleChoice(ScaleTable.Find("Diminished Whole-Half")!, 0);
        var chromatic = new ScaleChoice(ScaleTable.Find("Chromatic")!, 0);

        Assert.Equal([65], Harmonize.Added(60, eightNotes, HarmonyKind.Fourth, true, OutsideDirection.Up));
        Assert.Equal([68], Harmonize.Added(60, eightNotes, HarmonyKind.Fifth, true, OutsideDirection.Up));
        Assert.Equal([63], Harmonize.Added(60, chromatic, HarmonyKind.Third, true, OutsideDirection.Up));
        Assert.Equal([67], Harmonize.Added(60, chromatic, HarmonyKind.Fifth, true, OutsideDirection.Up));
    }
}
