using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Export;

public class TimeLimitTests
{
    [Fact]
    public void Run_ReturnsResult()
    {
        Assert.Equal(42, TimeLimit.Run(() => 42, "x"));
    }

    [Fact]
    public void Run_StuckWork_SaysTheWholeSentence()
    {
        using var release = new ManualResetEventSlim();

        var error = Assert.Throws<InvalidDataException>(() => TimeLimit.Run(
            () => release.Wait(Timeout.Infinite), "The MIDI file of this part could not be written", TimeSpan.FromSeconds(1)));
        release.Set();

        Assert.Equal("The MIDI file of this part could not be written within 1 seconds, so ScoreShaper stopped it. " +
            "Try again; if it happens again, write to me through Help > Support and say what you did.", error.Message);
    }

    [Fact]
    public void Run_PassesOnErrors()
    {
        Assert.Throws<FormatException>(() => TimeLimit.Run<int>(() => throw new FormatException("bad"), "x"));
    }

    [Fact]
    public void Run_CountsStuckWorkUntilItEnds()
    {
        using var release = new ManualResetEventSlim();
        int before = TimeLimit.StuckCount;

        Assert.Throws<InvalidDataException>(() => TimeLimit.Run(() => release.Wait(Timeout.Infinite), "x", TimeSpan.FromMilliseconds(50)));
        Assert.Equal(before + 1, TimeLimit.StuckCount);

        release.Set();
        SpinWait.SpinUntil(() => TimeLimit.StuckCount == before, TimeSpan.FromSeconds(30));
        Assert.Equal(before, TimeLimit.StuckCount);
    }

    [Fact]
    public void FinishWithinLimit_FinishThatNeverEnds_FailsWithAClearReason()
    {
        // A first beat whose old link points to the last rest of the next bar makes a loop of rests; alphaTab's walk
        // back over rests from the notes of bar 3 then never ends (the loop FinishChanges prevents by clearing links).
        var score = TestSongs.FromAlphaTex(":4 r r r r | r r r r | 0.6 0.6 0.6 0.6 |");
        var bars = score.Tracks[0].Staves[0].Bars;
        var firstBeat = bars[0].Voices[0].Beats[0];
        firstBeat.PreviousBeat = bars[1].Voices[0].Beats[^1];
        int before = TimeLimit.StuckCount;

        var error = Assert.Throws<InvalidDataException>(() => ScoreFacts.FinishWithinLimit(score, TimeSpan.FromMilliseconds(200)));
        Assert.StartsWith("The finishing step did not finish", error.Message);
        Assert.Equal(before + 1, TimeLimit.StuckCount);

        // Breaking the loop lets the stuck finish end, so it does not keep a core busy for the rest of the tests.
        firstBeat.PreviousBeat = null;
        SpinWait.SpinUntil(() => TimeLimit.StuckCount == before, TimeSpan.FromSeconds(30));
        Assert.Equal(before, TimeLimit.StuckCount);
    }
}
