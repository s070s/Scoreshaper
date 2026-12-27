using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A pickup is the end of a bar: beats, grid lines and beat numbers count from the bar line its full bar would have (R7-H04-002).</summary>
public class PianoRollPickupTests
{
    // A 4/4 pickup of three eighths: the second half of beat 3 and beat 4.
    private const string ThreeEighthPickup = "\\ts 4 4 \\ac :8 0.6 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |";
    private const int HiHat = 42;
    private const int TripletStep = 320;

    private static RollTimeMap TimeOf(string bars) => RollTimeMap.From(TestSongs.FromAlphaTex("\\title \"T\" . " + bars));

    [Fact]
    public void APickupOfThreeEighths_HasOneBeatLine_AndItsBeatsAreThreeAndFour()
    {
        var time = TimeOf(ThreeEighthPickup);
        long[] ticks = [0, 480, 960, 1440];

        Assert.Equal([480L], time.BeatLines(0));
        Assert.Equal([480L], time.GridSteps(0, 960));
        Assert.Equal([2400L, 3360, 4320], time.BeatLines(1));
        Assert.Equal(["1.3", "1.4", "1.4", "2.1"], ticks.Select(time.BarBeatText));
    }

    [Fact]
    public void APickupOfOneQuarter_IsBeatFour()
    {
        var time = TimeOf("\\ts 4 4 \\ac :4 0.6 | 0.6 0.6 0.6 0.6 |");

        Assert.Equal("1.4", time.BarBeatText(0));
        Assert.Empty(time.BeatLines(0));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 0)]
    [InlineData(300, 480)]
    [InlineData(700, 480)]
    public void Snap_InAPickup_GoesToTheLineOfTheSongOrTheStartOfTheBar(long tick, long expected)
    {
        Assert.Equal(expected, RollGrid.Snap(TimeOf(ThreeEighthPickup), tick, 960));
    }

    [Fact]
    public void GridSteppingAndRoundingUp_InAPickup_UseTheSameLines()
    {
        var time = TimeOf(ThreeEighthPickup);

        Assert.Equal(0, RollGrid.SnapDown(time, 100, 960));
        Assert.Equal(480, RollGrid.SnapDown(time, 500, 960));
        Assert.Equal(480, RollGrid.StepFrom(time, 0, 960, 1));
        Assert.Equal(0, RollGrid.StepFrom(time, 480, 960, -1));
        Assert.Equal(0, RollGrid.StepFrom(time, 0, 960, -1));
        Assert.Equal(480, RollOperationSupport.RoundUpToGrid(time, 100, 960));
        Assert.Equal(0, RollOperationSupport.RoundUpToGrid(time, 0, 960));
    }

    [Fact]
    public void TakingThePickupSignOff_MovesTheLines()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + ThreeEighthPickup);
        score.MasterBars[0].IsAnacrusis = false;

        var time = RollTimeMap.From(score);

        Assert.Equal([960L, 1920, 2880], time.BeatLines(0));
    }

    [Fact]
    public void FillDrumRow_EverySecondEighth_GivesAPickupTheHitsAFullBarHasAtItsEnd()
    {
        var screen = Screen("\\track \"D\" \\instrument percussion \\ac :8 r r r | r.1 |");
        var made = RollOperations.FillDrumRow(screen.Score, ModelOf(screen), HiHat, 2, 480, new RollTimeRange(0, 1440), default);

        ApplyAndCheckUndo(screen, made.Command);

        Assert.Equal([480L], ModelOf(screen).NotesInBar(0).Select(note => note.Start));
    }

    [Fact]
    public void ThreeTripletsOnBeatFourOfAPickup_AreWrittenAsOneGroupOfThree()
    {
        var screen = Screen("\\ac :8 r r r | r.1 |");
        RollNoteChange[] notes = [NewNote(480, TripletStep), NewNote(800, TripletStep), NewNote(1120, TripletStep)];

        ApplyAndCheckUndo(screen, Command(notes, TripletStep, GridTuplet.Triplet));

        var written = NoteBeats(screen.Score);
        Assert.Equal(3, written.Count);
        Assert.All(written, beat => Assert.Equal((3, 2), ((int)beat.TupletNumerator, (int)beat.TupletDenominator)));
        Assert.Equal(["480+320", "800+320", "1120+320"], NotesRead(screen.Score));
    }

    [Theory]
    [InlineData("1.1.0", "Bar 1 is a pickup with beats 3 to 4.")]
    [InlineData("1.3.0", "begins inside beat 3: the tick there goes from 480.")]
    public void ATypedPlace_BeforeThePickup_IsRefusedWithTheBeatsItHas(string place, string sentence)
    {
        var screen = Screen(ThreeEighthPickup);
        screen.Selection.SelectSong(screen.Score);
        var tool = EditorTools.Registry.ForId("exact-nudge")!;

        var result = tool.Run(screen, ToolValues.Defaults(tool.Fields).With("unit", "Exact position").With("position", place));

        Assert.False(result.Success);
        Assert.Contains(sentence, result.Message);
    }
}
