using GuitarProWizard.Core.Editing.PianoRoll;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class NoteFilterTests
{
    // Bar 0: E2 (40), A2 (45), F#2 (42), a rest. Bar 1: eight eighth notes of E2 (40).
    private const string Song = "\\title \"T\" . :4 0.6 5.6 2.6 r | :8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |";

    private static Score NewScore() => TestSongs.FromAlphaTex(Song);

    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static string Place(SelectedItem item) => $"{item.Position.Bar}.{item.Position.Beat}";

    private static string[] Places(IEnumerable<SelectedItem> items) => items.Select(Place).ToArray();

    private static readonly string[] EighthBeats = ["1.0", "1.1", "1.2", "1.3", "1.4", "1.5", "1.6", "1.7"];

    [Fact]
    public void Pitch_RangeKeepsTheEndsAndRejectsOutside()
    {
        var score = NewScore();

        Assert.Equal(["0.1", "0.2"], Places(new NoteFilter { LowestPitch = 42 }.Find(score)));
        Assert.Equal(["0.0", .. EighthBeats], Places(new NoteFilter { HighestPitch = 41 }.Find(score)));
        Assert.Equal(["0.2"], Places(new NoteFilter { LowestPitch = 42, HighestPitch = 44 }.Find(score)));
    }

    [Fact]
    public void Pitch_ClassesPickEveryOctave()
    {
        var score = NewScore();

        Assert.Equal(["0.0", .. EighthBeats], Places(new NoteFilter { PitchClasses = [4] }.Find(score)));
        Assert.Equal(["0.1"], Places(new NoteFilter { PitchClasses = [9] }.Find(score)));
        Assert.Equal(["0.1", "0.2"], Places(new NoteFilter { PitchClasses = [9, 6] }.Find(score)));
    }

    [Fact]
    public void Interval_ComparesWithTheNoteBeforeAcrossRestsAndBars()
    {
        var score = NewScore();

        // 40 -> 45 up 5, 45 -> 42 down 3, 42 -> (rest) -> 40 down 2, 40 -> 40 unison. The very first note has no note before it.
        Assert.Equal(["0.1"], Places(new NoteFilter { SmallestInterval = 4, LargestInterval = 6 }.Find(score)));
        Assert.Equal(["0.1"], Places(new NoteFilter { Direction = IntervalDirection.Up }.Find(score)));
        Assert.Equal(["0.2", "1.0"], Places(new NoteFilter { Direction = IntervalDirection.Down }.Find(score)));
        Assert.Equal(["0.2"], Places(new NoteFilter { SmallestInterval = 3, Direction = IntervalDirection.Down }.Find(score)));
        Assert.Equal(["1.1", "1.2", "1.3", "1.4", "1.5", "1.6", "1.7"], Places(new NoteFilter { LargestInterval = 0 }.Find(score)));
    }

    [Fact]
    public void Duration_RangeOnTheWrittenLength()
    {
        var score = NewScore();

        Assert.Equal(["0.0", "0.1", "0.2"], Places(new NoteFilter { ShortestTicks = 960 }.Find(score)));
        Assert.Equal(EighthBeats, Places(new NoteFilter { LongestTicks = 480 }.Find(score)));
        Assert.Empty(new NoteFilter { ShortestTicks = 961, LongestTicks = 1000 }.Find(score));
    }

    [Fact]
    public void Velocity_UsesTheExactValueElseTheDynamics()
    {
        var score = NewScore();
        NotePerformances.Set(BeatAt(score, 0, 2).Notes[0], new NotePerformance(Velocity: 100));
        int dynamicsVelocity = NoteFilter.VelocityOf(BeatAt(score, 0, 0).Notes[0]);

        Assert.Equal(["0.2"], Places(new NoteFilter { LowestVelocity = 100 }.Find(score)));
        Assert.Equal(["0.2"], Places(new NoteFilter { LowestVelocity = 100, HighestVelocity = 100 }.Find(score)));
        Assert.Equal(["0.0", "0.1", .. EighthBeats], Places(new NoteFilter { LowestVelocity = dynamicsVelocity, HighestVelocity = dynamicsVelocity }.Find(score)));
        Assert.Equal(15 + (16 * (int)DynamicValue.F), dynamicsVelocity);
    }

    [Fact]
    public void Technique_TakesANoteWithAnyOfTheNamedOnes()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {pm} 5.6 {v} 2.6 {st} 3.6 |");

        Assert.Equal(["0.0"], Places(new NoteFilter { Techniques = NoteTechnique.PalmMute }.Find(score)));
        Assert.Equal(["0.0", "0.1"], Places(new NoteFilter { Techniques = NoteTechnique.PalmMute | NoteTechnique.Vibrato }.Find(score)));
        Assert.Equal(["0.2"], Places(new NoteFilter { Techniques = NoteTechnique.Staccato }.Find(score)));
        Assert.Equal(["0.0", "0.1", "0.2", "0.3"], Places(new NoteFilter().Find(score)));
        Assert.Empty(new NoteFilter { Techniques = NoteTechnique.Bend | NoteTechnique.Harmonic }.Find(score));
    }

    [Fact]
    public void Keyswitch_PresenceAndExactNote()
    {
        var score = NewScore();
        NotePerformances.Set(BeatAt(score, 0, 1).Notes[0], new NotePerformance(Keyswitch: 24));

        Assert.Equal(["0.1"], Places(new NoteFilter { HasKeyswitch = true }.Find(score)));
        Assert.Equal(["0.1"], Places(new NoteFilter { Keyswitch = 24 }.Find(score)));
        Assert.Empty(new NoteFilter { Keyswitch = 25 }.Find(score));
        Assert.Equal(["0.0", "0.2", .. EighthBeats], Places(new NoteFilter { HasKeyswitch = false }.Find(score)));
    }

    [Fact]
    public void RestOrNote_EachTargetFindsOnlyItsOwn()
    {
        var score = NewScore();

        var rests = new NoteFilter { Target = NoteFilterTarget.Rests }.Find(score);
        var rest = Assert.Single(rests);
        Assert.Equal("0.3", Place(rest));
        Assert.True(rest.IsWholeBeat);
        Assert.DoesNotContain("0.3", Places(new NoteFilter().Find(score)));
        Assert.All(new NoteFilter().Find(score), item => Assert.False(item.IsWholeBeat));
        Assert.Empty(new NoteFilter { Target = NoteFilterTarget.Rests, LowestPitch = 0 }.Find(score));
        Assert.Equal(["0.3"], Places(new NoteFilter { Target = NoteFilterTarget.Rests, ShortestTicks = 960 }.Find(score)));
    }

    [Fact]
    public void Grid_StepAndOffsetPickPointsFromTheStartOfEachBar()
    {
        var score = NewScore();

        Assert.Equal(["1.0", "1.2", "1.4", "1.6"], Places(new NoteFilter { GridTicks = 480, GridStep = 2, GridOffset = 0, LongestTicks = 480 }.Find(score)));
        Assert.Equal(["1.1", "1.3", "1.5", "1.7"], Places(new NoteFilter { GridTicks = 480, GridStep = 2, GridOffset = 1 }.Find(score)));
        Assert.Equal(["1.3", "1.7"], Places(new NoteFilter { GridTicks = 480, GridStep = 4, GridOffset = 3 }.Find(score)));
        // Quarter notes sit on every second eighth point: points 0, 2, 4 of bar 0 are all even.
        Assert.Equal(["0.0", "0.1", "0.2"], Places(new NoteFilter { GridTicks = 480, GridStep = 2, GridOffset = 0, ShortestTicks = 960 }.Find(score)));
        Assert.Empty(new NoteFilter { GridTicks = 480, GridStep = 2, GridOffset = 1, ShortestTicks = 960 }.Find(score));
        // A beat that starts between two points never matches: on a half-note grid only the beats at 0 and 1920 ticks do.
        Assert.Equal(["0.0", "0.2", "1.0", "1.4"], Places(new NoteFilter { GridTicks = 1920 }.Find(score)));
    }

    [Fact]
    public void Rules_CombineWithAnd()
    {
        var score = NewScore();

        var filter = new NoteFilter { LowestPitch = 40, HighestPitch = 40, LongestTicks = 480, GridTicks = 480, GridStep = 4, GridOffset = 1 };
        Assert.Equal(["1.1", "1.5"], Places(filter.Find(score)));
        Assert.Empty((filter with { LowestPitch = 41, HighestPitch = 41 }).Find(score));
        Assert.Empty((filter with { Direction = IntervalDirection.Up }).Find(score));
    }

    [Fact]
    public void Range_LimitsTheSearchToTheSelection_AndEmptyMeansTheWholeSong()
    {
        var score = NewScore();
        var selection = new Selection();
        var filter = new NoteFilter { PitchClasses = [4] };

        Assert.Equal(["0.0", .. EighthBeats], Places(filter.Find(score, selection)));

        selection.SelectBars(score, 0, 0, 1, 1);
        Assert.Equal(EighthBeats, Places(filter.Find(score, selection)));

        selection.SelectNote(BeatAt(score, 1, 3).Notes[0]);
        Assert.Equal(["1.3"], Places(filter.Find(score, selection)));

        selection.SelectNote(BeatAt(score, 0, 1).Notes[0]);
        Assert.Empty(filter.Find(score, selection));
    }

    [Fact]
    public void Found_AreNormalItemsThatACommandAccepts()
    {
        var score = NewScore();
        var found = new NoteFilter { LowestPitch = 45 }.Find(score);

        var result = new TransposeSelectionCommand(found, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(47, (int)BeatAt(score, 0, 1).Notes[0].RealValue);
        Assert.Equal(42, (int)BeatAt(score, 0, 2).Notes[0].RealValue);
    }

    [Fact]
    public void Problem_NamesAnUnusableRule_AndFindRefusesIt()
    {
        Assert.Equal("", new NoteFilter().Problem());
        Assert.Contains("lowest value", new NoteFilter { LowestPitch = 50, HighestPitch = 40 }.Problem());
        Assert.Contains("pitch class", new NoteFilter { PitchClasses = [12] }.Problem());
        Assert.Contains("interval", new NoteFilter { SmallestInterval = -1 }.Problem());
        Assert.Contains("Velocity", new NoteFilter { HighestVelocity = 128 }.Problem());
        Assert.Contains("keyswitch", new NoteFilter { Keyswitch = 128 }.Problem());
        Assert.Contains("grid", new NoteFilter { GridTicks = 0 }.Problem());
        Assert.Contains("grid", new NoteFilter { GridTicks = 480, GridStep = 2, GridOffset = 2 }.Problem());
        Assert.Throws<ArgumentException>(() => new NoteFilter { GridTicks = 0 }.Find(NewScore()));
    }

    /// <summary>A whole note held over <paramref name="bars"/> bars; returns its first note.</summary>
    private static (Score Score, Note First) HeldNote(int bars)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 0.6 " + string.Concat(Enumerable.Repeat("| -.6 ", bars - 1)) + "|");
        return (score, BeatAt(score, 0, 0).Notes[0]);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Velocity_TheHeldPartsOfASoftNote_AreAsSoftAsTheNote(int parts)
    {
        var (score, first) = HeldNote(parts);
        NotePerformances.Set(first, new NotePerformance(Velocity: 40));
        string[] everyPart = [.. Enumerable.Range(0, parts).Select(bar => $"{bar}.0")];

        Assert.Empty(new NoteFilter { LowestVelocity = 90 }.Find(score));
        Assert.Equal(everyPart, Places(new NoteFilter { HighestVelocity = 50 }.Find(score)));
    }

    [Fact]
    public void Velocity_TheHeldPartCountsWithTheDynamicOfTheFirstNote()
    {
        var (score, first) = HeldNote(2);
        first.Dynamics = DynamicValue.P;
        BeatAt(score, 1, 0).Notes[0].Dynamics = DynamicValue.F;

        Assert.Empty(new NoteFilter { LowestVelocity = 90 }.Find(score));
        Assert.Equal(["0.0", "1.0"], Places(new NoteFilter { HighestVelocity = 50 }.Find(score)));
    }

    [Fact]
    public void Keyswitch_TheHeldPartHasTheKeyswitchOfTheNote()
    {
        var (score, first) = HeldNote(2);
        NotePerformances.Set(first, new NotePerformance(Keyswitch: 24));

        Assert.Empty(new NoteFilter { HasKeyswitch = false }.Find(score));
        Assert.Equal(["0.0", "1.0"], Places(new NoteFilter { Keyswitch = 24 }.Find(score)));
    }

    [Fact]
    public void Technique_CountsTheExactCurveOfANote_BendOrVibrato_AndAFlatOneIsNothing()
    {
        var score = NewScore();
        Note At(int beat) => BeatAt(score, 1, beat).Notes[0];
        NotePerformances.Set(At(0), new NotePerformance(PitchWheel: [new(0, 0), new(240, 1024)]));
        NotePerformances.Set(At(1), new NotePerformance(PitchWheel: BendCurve.Points(new BendSettings(BendDirection.Both, 4, 200, BendShape.Sine, 240), 480)));
        NotePerformances.Set(At(2), new NotePerformance(PitchWheel: [new(0, 0), new(240, 0)]));

        Assert.Equal(["1.0"], Places(new NoteFilter { Techniques = NoteTechnique.Bend }.Find(score)));
        Assert.Equal(["1.1"], Places(new NoteFilter { Techniques = NoteTechnique.Vibrato }.Find(score)));
        Assert.Equal(RollMark.Bend, RollMarks.Of(At(0)) & (RollMark.Bend | RollMark.Vibrato));
        Assert.Equal(RollMark.Vibrato, RollMarks.Of(At(1)) & (RollMark.Bend | RollMark.Vibrato));
        Assert.Equal(RollMark.None, RollMarks.Of(At(2)) & (RollMark.Bend | RollMark.Vibrato));
    }

    [Fact]
    public void Technique_KeepsTheMarks_ABendWithVibratoIsBoth_AndAVibratoOfTheBeatIsLit()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {b (0 4)} 5.6 2.6 r |");
        var bent = BeatAt(score, 0, 0).Notes[0];
        bent.Vibrato = VibratoType.Slight;
        BeatAt(score, 0, 1).Vibrato = VibratoType.Slight;

        Assert.Equal(["0.0"], Places(new NoteFilter { Techniques = NoteTechnique.Bend }.Find(score)));
        Assert.Equal(["0.0", "0.1"], Places(new NoteFilter { Techniques = NoteTechnique.Vibrato }.Find(score)));
        Assert.Equal(RollMark.Bend | RollMark.Vibrato, RollMarks.Of(bent) & (RollMark.Bend | RollMark.Vibrato));
        Assert.Equal(RollMark.Vibrato, RollMarks.Of(BeatAt(score, 0, 1).Notes[0]) & RollMark.Vibrato);
        Assert.True(RollMarks.IsLit(RollMark.Vibrato, RollMarks.Of(BeatAt(score, 0, 1).Notes[0])));
        Assert.False(RollMarks.IsLit(RollMark.Vibrato, RollMarks.Of(BeatAt(score, 0, 2).Notes[0])));
    }
}
