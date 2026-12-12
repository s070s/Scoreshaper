using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollPlaybackTimeTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int RoundingTicks = 2;
    private const int MillisecondDigits = 1;
    private const string FourFour = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";
    private const string TempoChanges = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | \\tempo 200 3.6 3.6 3.6 3.6 |";

    // Bars 1 and 2 are played three times: the bars play in the order 1, 2, 3, 2, 3, 2, 3, 4 (written bars 0, 1, 2, 1, 2, 1, 2, 3); a bar is 2400 ms at 100 BPM.
    private const string Repeats = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 3 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";
    private const double RepeatBarMilliseconds = 2400;

    private static EditorPlayback Prepared(string alphaTex)
    {
        var playback = new EditorPlayback(TestSongs.FromAlphaTex(alphaTex));
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return playback;
    }

    // ----- Milliseconds to written ticks -----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(500, Quarter)]
    [InlineData(1000, 2 * Quarter)]
    [InlineData(2000, BarTicks)]
    [InlineData(3500, BarTicks + (3 * Quarter))]
    public void WrittenTickAt_AtOneHundredTwentyBpm_MapsEveryQuarterExactly(double milliseconds, long expectedTick)
    {
        var playback = Prepared(FourFour);

        Assert.Equal(expectedTick, playback.WrittenTickAt(milliseconds));
    }

    [Fact]
    public void WrittenTickAt_AfterATempoChange_FollowsTheNewSpeed()
    {
        var playback = Prepared(TempoChanges);

        // Bar 1 runs at 60 BPM (1000 ms a quarter) from 2000 ms; bar 2 at 200 BPM (300 ms a quarter) from 6000 ms.
        Assert.InRange(playback.WrittenTickAt(3000)!.Value, BarTicks + Quarter - RoundingTicks, BarTicks + Quarter + RoundingTicks);
        Assert.InRange(playback.WrittenTickAt(6600)!.Value, (2 * BarTicks) + (2 * Quarter) - RoundingTicks, (2 * BarTicks) + (2 * Quarter) + RoundingTicks);
        Assert.Equal(3000, playback.MillisecondsAt(BarTicks + Quarter)!.Value, MillisecondDigits);
        Assert.Equal(6600, playback.MillisecondsAt((2 * BarTicks) + (2 * Quarter))!.Value, MillisecondDigits);
    }

    [Fact]
    public void WrittenTickAt_ARepeatedBar_MapsBothPassesToTheSameWrittenTicks()
    {
        var playback = Prepared(Repeats);
        double firstPass = RepeatBarMilliseconds + 600;
        double secondPass = (3 * RepeatBarMilliseconds) + 600;

        Assert.Equal(BarTicks + Quarter, playback.WrittenTickAt(firstPass));
        Assert.Equal(BarTicks + Quarter, playback.WrittenTickAt(secondPass));
    }

    [Fact]
    public void WrittenTickAt_BeforePrepareBeforeTheStartAndPastTheEnd_IsNull()
    {
        var unprepared = new EditorPlayback(TestSongs.FromAlphaTex(FourFour));
        var playback = Prepared(FourFour);

        Assert.Null(unprepared.WrittenTickAt(500));
        Assert.Null(playback.WrittenTickAt(-1));
        Assert.Null(playback.WrittenTickAt(4000));
        Assert.Null(playback.WrittenTickAt(60000));
    }

    // ----- Written ticks to milliseconds -----

    [Theory]
    [InlineData(0, 0)]
    [InlineData(Quarter, 500)]
    [InlineData(BarTicks, 2000)]
    [InlineData(BarTicks + (2 * Quarter), 3000)]
    public void MillisecondsAt_AtOneHundredTwentyBpm_MapsEveryQuarterExactly(long tick, double expectedMilliseconds)
    {
        var playback = Prepared(FourFour);

        Assert.Equal(expectedMilliseconds, playback.MillisecondsAt(tick)!.Value, MillisecondDigits);
    }

    [Fact]
    public void MillisecondsAt_PassZeroAndOne_GiveTheTimesOfTheFirstAndSecondPlay()
    {
        var playback = Prepared(Repeats);

        Assert.Equal(RepeatBarMilliseconds + 600, playback.MillisecondsAt(BarTicks + Quarter)!.Value, MillisecondDigits);
        Assert.Equal((3 * RepeatBarMilliseconds) + 600, playback.MillisecondsAt(BarTicks + Quarter, 1)!.Value, MillisecondDigits);
        Assert.Equal(RepeatBarMilliseconds + 600, playback.MillisecondsAt(BarTicks + Quarter, 0)!.Value, MillisecondDigits);
    }

    [Fact]
    public void MillisecondsAt_NoSuchPassOutsideTheSongOrBeforePrepare_IsNull()
    {
        var unprepared = new EditorPlayback(TestSongs.FromAlphaTex(FourFour));
        var playback = Prepared(FourFour);

        Assert.Null(unprepared.MillisecondsAt(Quarter));
        Assert.Null(playback.MillisecondsAt(Quarter, 1));
        Assert.Null(playback.MillisecondsAt(Quarter, -1));
        Assert.Null(playback.MillisecondsAt(2 * BarTicks));
        Assert.Null(playback.MillisecondsAt(-1));
    }

    // ----- A range of ticks -----

    [Fact]
    public void RangeOfTicks_ASelection_GivesItsMilliseconds()
    {
        var playback = Prepared(FourFour);

        var range = playback.RangeOfTicks(Quarter, BarTicks + Quarter)!.Value;

        Assert.Equal(500, range.From, MillisecondDigits);
        Assert.Equal(2500, range.Until, MillisecondDigits);
    }

    [Fact]
    public void RangeOfTicks_UpToTheSongEnd_EndsWhereTheSoundEnds()
    {
        var playback = Prepared(FourFour);

        var range = playback.RangeOfTicks(BarTicks, 2 * BarTicks)!.Value;

        Assert.Equal(2000, range.From, MillisecondDigits);
        Assert.Equal(4000, range.Until, MillisecondDigits);
    }

    [Fact]
    public void RangeOfTicks_AcrossARepeat_UsesTheFirstPass()
    {
        var playback = Prepared(Repeats);

        var range = playback.RangeOfTicks(BarTicks, 3 * BarTicks)!.Value;

        Assert.Equal(RepeatBarMilliseconds, range.From, MillisecondDigits);
        Assert.Equal(3 * RepeatBarMilliseconds, range.Until, MillisecondDigits);
    }

    [Fact]
    public void RangeOfTicks_EmptyBackwardsOrOutsideTheSong_IsNull()
    {
        var playback = Prepared(FourFour);

        Assert.Null(playback.RangeOfTicks(Quarter, Quarter));
        Assert.Null(playback.RangeOfTicks(2 * Quarter, Quarter));
        Assert.Null(playback.RangeOfTicks(2 * BarTicks, 3 * BarTicks));
        Assert.Null(new EditorPlayback(TestSongs.FromAlphaTex(FourFour)).RangeOfTicks(0, Quarter));
    }

    // ----- RollTimeRange -----

    [Fact]
    public void RollTimeRange_Normalized_PutsTheEarlierTickFirst()
    {
        Assert.Equal(new RollTimeRange(100, 1100), new RollTimeRange(1100, 100).Normalized());
        Assert.Equal(new RollTimeRange(100, 1100), new RollTimeRange(100, 1100).Normalized());
    }

    [Fact]
    public void RollTimeRange_IsEmptyAndContains_TreatTheEndAsOutside()
    {
        var range = new RollTimeRange(1100, 100);

        Assert.True(new RollTimeRange(960, 960).IsEmpty);
        Assert.False(range.IsEmpty);
        Assert.True(range.Contains(100));
        Assert.True(range.Contains(1099));
        Assert.False(range.Contains(1100));
        Assert.False(range.Contains(99));
        Assert.False(new RollTimeRange(960, 960).Contains(960));
    }

    [Fact]
    public void RollTimeRange_Snapped_MovesBothEndsToTheGrid()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(FourFour));

        Assert.Equal(new RollTimeRange(0, Quarter), new RollTimeRange(1100, 100).Snapped(time, Quarter));
        Assert.Equal(new RollTimeRange(Quarter, 3 * Quarter), new RollTimeRange(1000, 2800).Snapped(time, Quarter));
    }
}
