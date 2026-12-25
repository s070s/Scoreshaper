using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB-C12-B14 and B07: what the Tuner says aloud and when, and the note about strings it cannot hear.</summary>
public class TunerSpeechTests
{
    private static readonly TunerReading Low = new("A2", -20, false);
    private static readonly TunerReading High = new("A2", 20, false);
    private static readonly TunerReading Good = new("A2", 1, true);

    private static TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);

    [Theory]
    [InlineData(-20, false, "A2, too low, tighten")]
    [InlineData(20, false, "A2, too high, loosen")]
    [InlineData(1, true, "A2, in tune")]
    public void AReadingSteadyForASecond_IsSaid(double cents, bool isInTune, string sentence)
    {
        var state = new TunerState(null);
        var reading = new TunerReading("A2", cents, isInTune);

        Assert.Null(state.SentenceToSay(reading, At(10)));
        Assert.Null(state.SentenceToSay(reading, At(10.9)));
        Assert.Equal(sentence, state.SentenceToSay(reading, At(11)));
    }

    [Fact]
    public void AnUnchangedReading_IsNotSaidAgain_AlsoAfterAPause()
    {
        var state = SaidLowAtOneSecond();

        Assert.Null(state.SentenceToSay(Low, At(5)));
        Assert.Null(state.SentenceToSay(Low, At(9)));
        state.HearNothing();
        Assert.Null(state.SentenceToSay(Low, At(20)));
        Assert.Null(state.SentenceToSay(Low, At(22)));
    }

    [Fact]
    public void ANewDirection_IsSaid_ButNotSoonerThanThreeSecondsAfterTheLast()
    {
        var state = SaidLowAtOneSecond();

        Assert.Null(state.SentenceToSay(High, At(2.6)));
        Assert.Null(state.SentenceToSay(High, At(3.7)));
        Assert.Equal("A2, too high, loosen", state.SentenceToSay(High, At(4)));
    }

    [Fact]
    public void ReadingsWhileTheSentenceIsSpoken_DoNotCount()
    {
        var state = SaidLowAtOneSecond();

        Assert.Null(state.SentenceToSay(Good, At(1.1)));
        Assert.Null(state.SentenceToSay(Good, At(2.4)));
        Assert.Null(state.SentenceToSay(Good, At(4)));
        Assert.Equal("A2, in tune", state.SentenceToSay(Good, At(5)));
    }

    [Fact]
    public void AReadingThatChangesOrStops_StartsTheSecondAnew()
    {
        var state = new TunerState(null);

        Assert.Null(state.SentenceToSay(Low, At(10)));
        Assert.Null(state.SentenceToSay(High, At(10.8)));
        Assert.Null(state.SentenceToSay(High, At(11.5)));
        state.HearNothing();
        Assert.Null(state.SentenceToSay(High, At(12)));
        Assert.Equal("A2, too high, loosen", state.SentenceToSay(High, At(13)));
    }

    [Fact]
    public void StringsBelow20Hertz_AreNamedAsOnesTheTunerCannotHear()
    {
        var state = StateOfTuning("G1 D1 A0 D#0");

        Assert.Equal("The tuner cannot hear strings below 20 Hz (D#0).", state.UnheardText);
    }

    [Fact]
    public void ALowE_IsHeard_SoThereIsNoNote()
    {
        Assert.Equal("", StateOfTuning("G1 D1 A0 E0").UnheardText);
    }

    private static TunerState StateOfTuning(string tuning)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"B\" \\instrument 33 \\tuning {tuning} :4 r r r r |");
        return new TunerState(score.Tracks[0]);
    }

    private static TunerState SaidLowAtOneSecond()
    {
        var state = new TunerState(null);
        state.SentenceToSay(Low, At(0));
        Assert.NotNull(state.SentenceToSay(Low, At(1)));
        return state;
    }
}
