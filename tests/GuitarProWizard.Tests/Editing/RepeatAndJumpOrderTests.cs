using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB5-C04-B04: a repeat on the bar of a D.C. or D.S. is repeated, and endings with their own repeat signs play in turn.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RepeatAndJumpOrderTests
{
    private const string Bar = " :4 1.6 1.6 1.6 1.6 ";

    private static Score Song(string tex, params (int Bar, Direction Direction)[] directions)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + tex);
        directions.ToList().ForEach(entry => score.MasterBars[entry.Bar].AddDirection(entry.Direction));
        Assert.Equal("", JumpCheck.Problem(score));
        return score;
    }

    /// <summary>Four bars with a repeat over bars 3 and 4 (or more, by the count).</summary>
    private static Score RepeatAtTheEnd(int times, params (int Bar, Direction Direction)[] directions) =>
        Song($"{Bar}|{Bar}| \\ro{Bar}| \\rc {times}{Bar}|", directions);

    /// <summary>The written bars (counted from 1) in the order the MIDI writer plays them.</summary>
    private static string PlayedOrder(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    [Theory]
    [InlineData(2, "1 2 3 4 3 4 1 2")]
    [InlineData(3, "1 2 3 4 3 4 3 4 1 2")]
    public void ADaCapoAlFineOnARepeatEnd_JumpsAfterTheRepeat(int times, string expected)
    {
        var score = RepeatAtTheEnd(times, (1, Direction.TargetFine), (3, Direction.JumpDaCapoAlFine));

        Assert.Equal(expected, PlayedOrder(score));
    }

    [Fact]
    public void APlainDaCapoOnARepeatEnd_PlaysEachBarOnceAfterTheJump()
    {
        Assert.Equal("1 2 3 4 3 4 1 2 3 4", PlayedOrder(RepeatAtTheEnd(2, (3, Direction.JumpDaCapo))));
    }

    [Fact]
    public void ADalSegnoAlCodaOnARepeatEnd_LeavesAtTheToCoda()
    {
        var score = Song(
            $"{Bar}|{Bar}| \\ro{Bar}| \\rc 2{Bar}|{Bar}|",
            (1, Direction.TargetSegno), (1, Direction.JumpDaCoda), (3, Direction.JumpDalSegnoAlCoda), (4, Direction.TargetCoda));

        Assert.Equal("1 2 3 4 3 4 2 5", PlayedOrder(score));
    }

    [Fact]
    public void BehindTheBarOfTheJump_RepeatsCountAgain()
    {
        var score = Song($"{Bar}|{Bar}| \\ro{Bar}| \\rc 2{Bar}|", (0, Direction.TargetSegno), (1, Direction.JumpDalSegno));

        Assert.Equal("1 2 1 2 3 4 3 4", PlayedOrder(score));
    }

    [Fact]
    public void TwoDalSegnos_AreBothTaken()
    {
        var score = Song($"{Bar}|{Bar}|{Bar}|{Bar}|", (0, Direction.TargetSegno), (1, Direction.JumpDalSegno), (3, Direction.JumpDalSegno));

        Assert.Equal("1 2 1 2 3 4 1 2 3 4", PlayedOrder(score));
    }

    [Fact]
    public void TwoDalSegnos_WithTheirOwnSegno_AreBothTaken()
    {
        var score = Song($"{Bar}|{Bar}|{Bar}|{Bar}|",
            (0, Direction.TargetSegno), (1, Direction.JumpDalSegno), (2, Direction.TargetSegno), (3, Direction.JumpDalSegno));

        Assert.Equal("1 2 1 2 3 4 3 4", PlayedOrder(score));
    }

    [Fact]
    public void RepeatsAndEndingsBehindTheJumpBar_ArePlayed()
    {
        var score = Song($"{Bar}|{Bar}| \\ro{Bar}| \\ae 1 \\rc 2{Bar}| \\ae 2{Bar}|", (0, Direction.TargetSegno), (1, Direction.JumpDalSegno));

        Assert.Equal("1 2 1 2 3 4 3 5", PlayedOrder(score));
    }

    [Fact]
    public void TheJumpWindow_SaysThatThePlayerGoesBackOnce()
    {
        var instruction = Assert.Single(JumpTool.Fields, field => field.Label == "Instruction");

        Assert.Equal("The player jumps once at the end of this bar; To Coda and To Double Coda only after a jump back.", instruction.Explanation);
    }

    [Fact]
    public void ThePlayLine_AndALoop_FollowTheSecondRound()
    {
        var score = RepeatAtTheEnd(2, (1, Direction.TargetFine), (3, Direction.JumpDaCapoAlFine));
        var playback = new EditorPlayback(score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);

        var starts = playback.StartsInMilliseconds(0, new PlayPosition(3, 0));
        var loop = playback.RangeOfLoopTicks((long)score.MasterBars[2].Start, (long)score.MasterBars[3].Start + 3840)!.Value;

        Assert.Equal([6000, 10000], starts.Select(start => Math.Round(start)));
        Assert.Equal(new PlayPosition(3, 0), playback.PositionAt(0, starts[1] + 1));
        Assert.Equal((4000, 12000), (Math.Round(loop.From), Math.Round(loop.Until)));
    }

    [Theory]
    // Endings 1 and 2 with their own signs, then ending 3.
    [InlineData("\\ro |B| \\ae 1 \\rc 2 |B| \\ae 2 \\rc 2 |B| \\ae 3 |B|", "1 2 1 3 1 4")]
    [InlineData("\\ro |B| \\ae 1 \\rc 2 |B| \\ae 2 \\rc 2 |B||B|", "1 2 1 3 4")]
    // One ending "1. 2." with a sign for two times, then a third ending.
    [InlineData("\\ro |B| \\ae (1 2) \\rc 2 |B| \\ae 3 |B|", "1 2 1 2 1 3")]
    // The song of ScoreBuilderTests.ExpandOrder_FollowsThreeEndings.
    [InlineData("|B| \\ro |B| \\ae 1 \\rc 3 |B| \\ae 2 \\rc 3 |B| \\ae 3 |B||B| \\rc 2 |B|", "1 2 3 2 4 2 5 6 7 6 7")]
    public void EndingsDecideTheRounds_InPlayAndWhenRepeatsAreWrittenOut(string bars, string expected)
    {
        // "|B|" stands for one bar, after the signs that go before its notes.
        var tex = string.Join("|", bars.Split("|B|")[..^1].Select(signs => signs + Bar));
        var score = Song(tex + "|");

        var writtenOut = RepeatWriter.ExpandOrder(BarInfoReader.Read(score));

        Assert.Equal(expected, PlayedOrder(score));
        Assert.Equal(expected, string.Join(" ", writtenOut.Select(index => index + 1)));
    }
}
