using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Natural harmonics come back when the old tuning is set again (SS-QB9-C03-C03).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HarmonicReturnTests
{
    private const int Strings = 6;
    private static readonly int[] DStandard = [38, 43, 48, 53, 57, 62];
    private static readonly int[] Standard = [40, 45, 50, 55, 59, 64];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    private static Score Song(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static List<Note> Notes(Score score) => TrackSongs.Notes(score.Tracks[0]).ToList();

    private static List<(int String, int Fret, HarmonicType Kind, double Value, int Pitch)> Facts(Score score) =>
        [.. Notes(score).Select(note => ((int)note.String, (int)note.Fret, note.HarmonicType, note.HarmonicValue, (int)note.RealValue))];

    /// <summary>Retunes keeping the sound, proves every note sounds as before after saving.</summary>
    private static void Retune(Score score, int[] lowToHigh)
    {
        var plan = new PitchPlan { NewTunings = new Dictionary<(int, int), NewTuning> { [(0, 0)] = new NewTuning(lowToHigh, "New") } };
        var verifier = PitchVerifier.Before(score, plan);
        Repitcher.Apply(score, plan);
        Assert.Equal("", verifier.Check(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(19)]
    [InlineData(24)]
    public void ANaturalHarmonicThatCannotLeaveItsString_IsTheSameAfterAWholeStepDownAndBack(int fret)
    {
        var score = Song($":4 ({fret}.6{{nh}} 2.5 2.4 2.3 3.2 3.1) r r r |");
        var before = Facts(score);

        Retune(score, DStandard);
        Retune(score, Standard);

        Assert.Equal(before, Facts(score));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(19)]
    [InlineData(24)]
    public void ANaturalHarmonicAlone_IsNaturalWithItsPitchAgain_FromEveryString(int fret)
    {
        for (int stringNumber = 1; stringNumber <= Strings; stringNumber++)
        {
            var score = Song($":4 {fret}.{stringNumber}{{nh}} r r r |");
            int pitch = (int)Notes(score)[0].RealValue;

            Retune(score, DStandard);
            Retune(score, Standard);

            Assert.Equal((HarmonicType.Natural, pitch), (Notes(score)[0].HarmonicType, (int)Notes(score)[0].RealValue));
        }
    }

    [Fact]
    public void AHeldHarmonic_IsNaturalOnEveryTiedPartAgain()
    {
        var score = Song(":2 5.6{nh} -.6 |");

        Retune(score, DStandard);
        Retune(score, Standard);

        Assert.Equal([(1, 5, HarmonicType.Natural), (1, 5, HarmonicType.Natural)], Facts(score).Select(note => (note.String, note.Fret, note.Kind)));
    }

    [Theory]
    [InlineData(3, HarmonicType.Artificial)]
    [InlineData(3, HarmonicType.Pinch)]
    public void AFrettedHarmonicOfAnotherKind_KeepsItsKindAndPlace(int fret, HarmonicType kind)
    {
        var score = Song($":4 {fret}.6 r r r |");
        Notes(score)[0].HarmonicType = kind;
        Notes(score)[0].HarmonicValue = 12;
        var before = Facts(score);

        Retune(score, DStandard);
        Retune(score, Standard);

        Assert.Equal(before, Facts(score));
    }

    [Fact]
    public void AnArtificialHarmonicOnTheOpenString_StaysArtificial()
    {
        var score = Song(":4 0.5 r r r |");
        Notes(score)[0].HarmonicType = HarmonicType.Artificial;
        Notes(score)[0].HarmonicValue = 12;

        // The A string does not move in Drop D, so the note stays where it was.
        Retune(score, DropD);

        Assert.Equal((2, 0, HarmonicType.Artificial), (Facts(score)[0].String, Facts(score)[0].Fret, Facts(score)[0].Kind));
    }
}
