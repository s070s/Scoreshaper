using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollTimeMapTests
{
    private const int Quarter = 960;
    private const int FourFourBar = Quarter * 4;
    private const string FourFourBars = "\\title \"T\" . \\ts 4 4 :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    private const string SixEightThenThreeFour =
        "\\title \"T\" . \\ts 6 8 :8 0.6 0.6 0.6 0.6 0.6 0.6 | \\ts 3 4 :4 0.6 0.6 0.6 |";

    [Fact]
    public void From_FourFourBars_GivesStartsEndsAndSongEnd()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        Assert.Equal(3, time.BarCount);
        Assert.Equal(0, time.BarStart(0));
        Assert.Equal(FourFourBar, time.BarEnd(0));
        Assert.Equal(FourFourBar * 2, time.BarStart(2));
        Assert.Equal(FourFourBar * 3, time.SongEnd);
        Assert.Equal(Quarter, time.BeatTicks(1));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(FourFourBar - 1, 0)]
    [InlineData(FourFourBar, 1)]
    [InlineData(FourFourBar * 2, 2)]
    public void BarAt_FindsTheBarOfATick(long tick, int expectedBar)
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        Assert.Equal(expectedBar, time.BarAt(tick));
    }

    [Fact]
    public void BarAt_ClampsBeforeTheStartAndAtOrAfterTheEnd()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        Assert.Equal(0, time.BarAt(-500));
        Assert.Equal(2, time.BarAt(time.SongEnd));
        Assert.Equal(2, time.BarAt(time.SongEnd + 99999));
    }

    [Fact]
    public void BarBeatText_CountsBarAndBeatFromOne()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        Assert.Equal("1.1", time.BarBeatText(0));
        Assert.Equal("1.4", time.BarBeatText(Quarter * 3 + 10));
        Assert.Equal("2.1", time.BarBeatText(FourFourBar));
        Assert.Equal("3.3", time.BarBeatText((FourFourBar * 2) + (Quarter * 2)));
        Assert.Equal("1.1", time.BarBeatText(-10));
    }

    [Fact]
    public void BeatTicks_CompoundTimeIsADottedQuarter_AndTimeSignatureChangesMoveTheBars()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(SixEightThenThreeFour));

        Assert.Equal(Quarter * 3 / 2, time.BeatTicks(0));
        Assert.Equal(Quarter, time.BeatTicks(1));
        Assert.Equal(Quarter * 3, time.BarEnd(0));
        Assert.Equal(time.BarEnd(0), time.BarStart(1));
        Assert.Equal(Quarter * 6, time.SongEnd);
        Assert.Equal(1, time.BarAt(Quarter * 3));
        Assert.Equal("1.2", time.BarBeatText((Quarter * 3 / 2) + 1));
        Assert.Equal("2.3", time.BarBeatText(Quarter * 5));
    }

    [Fact]
    public void GridSteps_ListsEveryStepInsideTheBar()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        var eighths = time.GridSteps(1, Quarter / 2).ToList();

        Assert.Equal(8, eighths.Count);
        Assert.Equal(FourFourBar, eighths[0]);
        Assert.Equal(FourFourBar + (Quarter * 7 / 2), eighths[^1]);
        Assert.Equal(2, time.GridSteps(2, FourFourBar / 2).Count());
        Assert.Single(time.GridSteps(0, FourFourBar * 2));
    }

    [Fact]
    public void GridSteps_RefusesAStepOfZero()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFourBars));

        Assert.Throws<ArgumentOutOfRangeException>(() => time.GridSteps(0, 0).ToList());
    }
}
