using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollGridTests
{
    private const int Quarter = 960;
    private const int EighthTriplet = 320;
    private const int SixteenthTriplet = 160;
    private const int OpenLowA = 45;
    private const string FourFour = "\\title \"T\" . \\ts 4 4 :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    private const string ThreeFour = "\\title \"T\" . \\ts 3 4 :4 0.6 0.6 0.6 | 0.6 0.6 0.6 |";
    private const string SixEight = "\\title \"T\" . \\ts 6 8 :8 0.6 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 0.6 |";
    private const string SevenEight = "\\title \"T\" . \\ts 7 8 :8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |";

    private static RollTimeMap TimeOf(string alphaTex) => RollTimeMap.From(TestSongs.FromAlphaTex(alphaTex));

    // ----- Steps and auto step -----

    [Fact]
    public void Steps_ListStraightTripletAndDottedStepsWithTheirTicks()
    {
        var listed = RollGrid.Steps.Select(step => $"{step.Name}={step.Ticks}").ToList();

        Assert.Equal(
            [
                "1/1=3840", "1/2=1920", "1/4=960", "1/8=480", "1/16=240", "1/32=120", "1/64=60",
                "1/2 triplet=1280", "1/4 triplet=640", "1/8 triplet=320", "1/16 triplet=160",
                "1/4 dotted=1440", "1/8 dotted=720", "1/16 dotted=360",
            ],
            listed);
        Assert.All(RollGrid.Steps.Where(step => step.IsTriplet || step.Name.Contains("triplet", StringComparison.Ordinal)), step => Assert.True(step.IsTriplet && !step.IsDotted));
        Assert.All(RollGrid.Steps.Where(step => step.IsDotted || step.Name.Contains("dotted", StringComparison.Ordinal)), step => Assert.True(step.IsDotted && !step.IsTriplet));
        Assert.All(RollGrid.Steps.Take(7), step => Assert.False(step.IsTriplet || step.IsDotted));
    }

    // ----- Snap -----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(479, 0)]
    [InlineData(481, 960)]
    [InlineData(1439, 960)]
    [InlineData(1440, 1920)]
    [InlineData(3839, 3840)]
    [InlineData(3840 + 100, 3840)]
    [InlineData(3840 + 1500, 3840 + 1920)]
    public void Snap_InFourFour_RoundsToTheNearestQuarterCountedFromTheBarStart(long tick, long expected)
    {
        Assert.Equal(expected, RollGrid.Snap(TimeOf(FourFour), tick, Quarter));
    }

    [Fact]
    public void Snap_BeforeTheSong_GivesTickZero()
    {
        Assert.Equal(0, RollGrid.Snap(TimeOf(FourFour), -300, Quarter));
        Assert.Equal(0, RollGrid.SnapDown(TimeOf(FourFour), -300, Quarter));
    }

    [Fact]
    public void Snap_InThreeFour_CountsFromEachBarStart()
    {
        var time = TimeOf(ThreeFour);

        Assert.Equal(2880, RollGrid.Snap(time, 2800, Quarter));
        Assert.Equal(2880 + 960, RollGrid.Snap(time, 2880 + 700, Quarter));
        Assert.Equal(1920, RollGrid.Snap(time, 2800, 1920));
        Assert.Equal(2880, RollGrid.Snap(time, 2900, 1920));
    }

    [Fact]
    public void Snap_InSixEight_CountsDottedQuarterBeatsAndEighthsFromTheBarStart()
    {
        var time = TimeOf(SixEight);

        Assert.Equal(1440, RollGrid.Snap(time, 1000, time.BeatTicks(0)));
        Assert.Equal(2880 + 480, RollGrid.Snap(time, 2880 + 520, 480));
        Assert.Equal(2880, RollGrid.Snap(time, 2880 + 200, 480));
    }

    [Fact]
    public void Snap_InSevenEight_StepsCountFromTheBarStartAndNeverPassTheBarLine()
    {
        var time = TimeOf(SevenEight);
        int barLength = 3360;

        Assert.Equal(barLength, time.BarEnd(0));
        Assert.Equal(2880, RollGrid.Snap(time, 3300, Quarter));
        Assert.Equal(barLength, RollGrid.Snap(time, 3300, 1920));
        Assert.Equal(barLength, RollGrid.Snap(time, 3359, 720));
        Assert.Equal(barLength + 480, RollGrid.Snap(time, barLength + 500, 480));
        Assert.Equal(barLength, RollGrid.Snap(time, barLength + 100, Quarter));
    }

    [Fact]
    public void SnapDown_RoundsDownCountedFromTheBarStart()
    {
        var time = TimeOf(SevenEight);

        Assert.Equal(960, RollGrid.SnapDown(time, 1439, Quarter));
        Assert.Equal(2880, RollGrid.SnapDown(time, 3359, Quarter));
        Assert.Equal(3360 + 960, RollGrid.SnapDown(time, 3360 + 1500, Quarter));
    }

    [Fact]
    public void Snap_WithoutAStep_KeepsTheTick()
    {
        var time = TimeOf(FourFour);

        Assert.Equal(777, RollGrid.Snap(time, 777, 0));
        Assert.Equal(777, RollGrid.SnapDown(time, 777, 0));
    }

    [Theory]
    [InlineData(500, 480)]
    [InlineData(-500, -480)]
    [InlineData(240, 480)]
    [InlineData(-240, -480)]
    [InlineData(239, 0)]
    [InlineData(1000, 960)]
    public void SnapDelta_RoundsToWholeSteps(long delta, long expected)
    {
        Assert.Equal(expected, RollGrid.SnapDelta(delta, 480));
    }

    [Fact]
    public void SnapDelta_WithoutAStep_KeepsTheDistance()
    {
        Assert.Equal(123, RollGrid.SnapDelta(123, 0));
    }

    // ----- Triplets written as tuplets (BR-GB5) -----

    private static EditorScreen Screen(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + bars), "", SongPlace.New, [], []));

    private static RollChangeCommand Command(IReadOnlyList<RollNoteChange> additions, int gridStepTicks, bool tripletGrid) =>
        new(0, 0, 0, [], additions, "Test change", gridStepTicks, tripletGrid);

    private static RollNoteChange NewNote(long start, int ticks, int pitch = OpenLowA) => new(start, ticks, ticks, pitch);

    private static List<Beat> BeatsOf(Score score, int bar = 0) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats];

    private static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    /// <summary>One text per beat, "start+length:duration-or-rest[tuplet]", so a test checks beat by beat.</summary>
    private static string Describe(Score score, int bar = 0)
    {
        var parts = new List<string>();
        double cursor = 0;
        foreach (var beat in BeatsOf(score, bar))
        {
            string what = beat.Notes.Count == 0 ? "r" : string.Join(",", beat.Notes.Select(note => (int)note.RealValue));
            string tuplet = IsTuplet(beat) ? $"[{beat.TupletNumerator}:{beat.TupletDenominator}]" : "";
            parts.Add($"{Math.Round(cursor)}+{Math.Round(beat.DisplayDuration)}:{beat.Duration}{(beat.Dots > 0 ? "." : "")}:{what}{tuplet}");
            cursor += beat.DisplayDuration;
        }

        return string.Join(" ", parts);
    }

    private static List<(long Start, int Written)> NotesRead(Score score)
    {
        var layout = VoiceLayout.Read(score, 0, 0, 0, 0, score.MasterBars.Count - 1);
        return [.. layout.Notes.OrderBy(note => note.Start).Select(note => (note.Start, note.WrittenTicks))];
    }

    private static void AssertDone(EditResult result) => Assert.True(result.Success, result.Message);

    [Fact]
    public void TripletGrid_ThreeEighthTripletNotesInAnEmptyBeat_AreWrittenAsOneThreeInTwoTuplet()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(0, EighthTriplet), NewNote(EighthTriplet, EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };

        AssertDone(screen.Apply(Command(additions, EighthTriplet, tripletGrid: true)));

        var beats = BeatsOf(screen.Score);
        Assert.Equal(5, beats.Count);
        foreach (var beat in beats.Take(3))
        {
            Assert.Equal(Duration.Eighth, beat.Duration);
            Assert.Equal(0, (int)beat.Dots);
            Assert.Equal(3, (int)beat.TupletNumerator);
            Assert.Equal(2, (int)beat.TupletDenominator);
            Assert.Equal(EighthTriplet, (int)Math.Round(beat.DisplayDuration));
            Assert.Equal(OpenLowA, (int)beat.Notes.Single().RealValue);
            Assert.Equal(0, (int)(NotePerformances.Get(beat.Notes.Single())?.OffsetTicks ?? 0));
        }

        Assert.All(beats.Skip(3), beat => Assert.False(IsTuplet(beat)));
        Assert.Equal(
            "0+320:Eighth:45[3:2] 320+320:Eighth:45[3:2] 640+320:Eighth:45[3:2] 960+960:Quarter:r 1920+1920:Half:r",
            Describe(screen.Score));
        Assert.Equal([(0L, 320), (320L, 320), (640L, 320)], NotesRead(screen.Score));
    }

    [Fact]
    public void TripletGrid_OneEighthTripletNoteAloneInABeat_IsWrittenWithTupletRestsAround()
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([NewNote(Quarter + EighthTriplet, EighthTriplet)], EighthTriplet, tripletGrid: true)));

        Assert.Equal(
            "0+960:Quarter:r 960+320:Eighth:r[3:2] 1280+320:Eighth:45[3:2] 1600+320:Eighth:r[3:2] 1920+1920:Half:r",
            Describe(screen.Score));
        Assert.Equal([(1280L, 320)], NotesRead(screen.Score));
    }

    [Fact]
    public void TripletGrid_ALongerTripletNote_IsWrittenAsAQuarterInTheTuplet()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(0, 2 * EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };

        AssertDone(screen.Apply(Command(additions, EighthTriplet, tripletGrid: true)));

        Assert.StartsWith("0+640:Quarter:45[3:2] 640+320:Eighth:45[3:2] 960+960:Quarter:r", Describe(screen.Score));
        Assert.Equal([(0L, 640), (640L, 320)], NotesRead(screen.Score));
    }

    [Fact]
    public void TripletGrid_ThreeSixteenthTripletNotesInHalfABeat_AreAThreeInTwoTuplet()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(Quarter, SixteenthTriplet), NewNote(Quarter + SixteenthTriplet, SixteenthTriplet), NewNote(Quarter + (2 * SixteenthTriplet), SixteenthTriplet) };

        AssertDone(screen.Apply(Command(additions, SixteenthTriplet, tripletGrid: true)));

        Assert.StartsWith(
            "0+960:Quarter:r 960+160:Sixteenth:45[3:2] 1120+160:Sixteenth:45[3:2] 1280+160:Sixteenth:45[3:2]",
            Describe(screen.Score));
        Assert.Equal([(960L, 160), (1120L, 160), (1280L, 160)], NotesRead(screen.Score));
    }

    [Fact]
    public void TripletGrid_NotesOfATripletLengthOnTheStraightPositions_AreEachATupletWithRests()
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([NewNote(Quarter, EighthTriplet), NewNote(2 * Quarter, EighthTriplet)], EighthTriplet, tripletGrid: true)));

        Assert.Equal(
            "0+960:Quarter:r 960+320:Eighth:45[3:2] 1280+640:Quarter:r[3:2] 1920+320:Eighth:45[3:2] 2240+640:Quarter:r[3:2] 2880+960:Quarter:r",
            Describe(screen.Score));
        Assert.Equal([960L, 1920L], NotesRead(screen.Score).Select(note => note.Start));
    }

    [Fact]
    public void TripletGrid_ANoteThatRunsPastTheStretch_FallsBackToOffsets()
    {
        var screen = Screen(":1 r |");

        AssertDone(screen.Apply(Command([NewNote(EighthTriplet, Quarter)], EighthTriplet, tripletGrid: true)));

        Assert.All(BeatsOf(screen.Score), beat => Assert.False(IsTuplet(beat)));
        Assert.Equal(EighthTriplet, NotesRead(screen.Score).Single().Start);
    }

    [Fact]
    public void StraightGrid_WritesTheSameAsNoGridAtAll()
    {
        var withGrid = Screen(":1 r |");
        var without = Screen(":1 r |");
        var additions = new[] { NewNote(Quarter, Quarter) };

        AssertDone(withGrid.Apply(Command(additions, Quarter, tripletGrid: false)));
        AssertDone(without.Apply(new RollChangeCommand(0, 0, 0, [], additions, "Test change")));

        Assert.Equal("0+960:Quarter:r 960+960:Quarter:45 1920+1920:Half:r", Describe(withGrid.Score));
        Assert.Equal(Describe(without.Score), Describe(withGrid.Score));
    }

    [Fact]
    public void StraightGrid_TripletPositions_StillUseOffsetsAsBefore()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(0, EighthTriplet), NewNote(EighthTriplet, EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };

        AssertDone(screen.Apply(Command(additions, 60, tripletGrid: false)));

        Assert.All(BeatsOf(screen.Score), beat => Assert.False(IsTuplet(beat)));
        Assert.Equal([0L, 320L, 640L], NotesRead(screen.Score).Select(note => note.Start));
    }

    [Fact]
    public void TripletGrid_UndoRestoresTheSavedContentAndRedoRepeatsIt()
    {
        var additions = new[] { NewNote(0, EighthTriplet), NewNote(EighthTriplet, EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };
        EditTestHelper.AssertUndoRestoresBytes(Screen(":1 r |").Score, Command(additions, EighthTriplet, tripletGrid: true));

        var screen = Screen(":1 r |");
        AssertDone(screen.Apply(Command(additions, EighthTriplet, tripletGrid: true)));
        string written = Describe(screen.Score);
        AssertDone(screen.Undo());
        AssertDone(screen.Redo());
        Assert.Equal(written, Describe(screen.Score));
    }

    [Fact]
    public void TripletGrid_SavedAsGuitarProAndOpenedAgain_KeepsTheTriplet()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(0, EighthTriplet), NewNote(EighthTriplet, EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };
        AssertDone(screen.Apply(Command(additions, EighthTriplet, tripletGrid: true)));

        var reopened = TestSongs.RoundTrip(screen.Score);

        Assert.Equal(Describe(screen.Score), Describe(reopened));
        Assert.Equal(EditTestHelper.NoteFacts(screen.Score), EditTestHelper.NoteFacts(reopened));
        Assert.Equal([(0L, 320), (320L, 320), (640L, 320)], NotesRead(reopened));
    }

    [Fact]
    public void TripletGrid_ATimeEditInABarWithAWrittenTuplet_KeepsTheTupletAndWritesTheNewNote()
    {
        var screen = Screen(":1 r |");
        var additions = new[] { NewNote(0, EighthTriplet), NewNote(EighthTriplet, EighthTriplet), NewNote(2 * EighthTriplet, EighthTriplet) };
        AssertDone(screen.Apply(Command(additions, EighthTriplet, tripletGrid: true)));

        AssertDone(screen.Apply(Command([NewNote(2 * Quarter, Quarter)], EighthTriplet, tripletGrid: true)));

        Assert.Equal(
            "0+320:Eighth:45[3:2] 320+320:Eighth:45[3:2] 640+320:Eighth:45[3:2] 960+960:Quarter:r 1920+960:Quarter:45 2880+960:Quarter:r",
            Describe(screen.Score));
    }

    [Fact]
    public void TripletGrid_InThreeFourAndSecondBar_WritesTheTupletOnTheBarGrid()
    {
        var screen = Screen("\\ts 3 4 :4 r r r | r r r |");

        AssertDone(screen.Apply(Command([NewNote(2880 + Quarter + EighthTriplet, EighthTriplet)], EighthTriplet, tripletGrid: true)));

        Assert.Contains("[3:2]", Describe(screen.Score, 1));
        Assert.Equal([(2880L + Quarter + EighthTriplet, 320)], NotesRead(screen.Score));
    }

    // ----- Behind the song: counted in the bars a new note would add -----

    private const string NineEight = "\\title \"T\" . \\ts 9 8 :8 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |";

    [Theory]
    [InlineData(ThreeFour, 1920, 100, 0, 0)]
    [InlineData(ThreeFour, 1920, 900, 0, 0)]
    [InlineData(ThreeFour, 1920, 2800, 1920, 1920)]
    [InlineData(ThreeFour, 1920, 2880 + 100, 2880, 2880)]
    [InlineData(SevenEight, Quarter, 40, 0, 0)]
    [InlineData(SevenEight, Quarter, 1100, 960, 960)]
    [InlineData(SevenEight, Quarter, 3300, 2880, 2880)]
    public void BehindTheSong_TheStepsCountFromTheStartOfTheAddedBar(string song, int step, int behind, int nearest, int down)
    {
        var time = TimeOf(song);

        Assert.Equal(time.SongEnd + nearest, RollGrid.Snap(time, time.SongEnd + behind, step, allowsPastEnd: true));
        Assert.Equal(time.SongEnd + down, RollGrid.SnapDown(time, time.SongEnd + behind, step));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(5000)]
    public void Snap_BehindTheSong_WithoutPermissionToPass_GivesTheSongEnd(int behind)
    {
        var time = TimeOf(NineEight);

        Assert.Equal(time.SongEnd, RollGrid.Snap(time, time.SongEnd + behind, 1920));
    }
}
