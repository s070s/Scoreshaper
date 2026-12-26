using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new bend or slide on a held note also changes the bend of the parts tied after it.</summary>
public class HeldBendTests
{
    private const string Held = "17.3 -.3 -.3 r |";
    private const int Half = 2;
    private const int Whole = 4;
    private const string Changed = "The bend of the held note was changed too.";

    private static Note Part(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static List<int> Heights(Score score, int beat) => [.. Part(score, beat).BendPoints?.Select(point => (int)point.Value) ?? []];

    private static GuitarBendCommand Bend(int beat, GuitarBendKind kind, int quarters) =>
        new([new SelectedItem(Beat(0, beat), null)], new GuitarBendSettings(kind, quarters));

    /// <summary>A whole-tone pre-bend, then these kinds on the second and third part.</summary>
    private static Score PreBent(GuitarBendKind? second, GuitarBendKind? third)
    {
        var score = TestSongs.FromAlphaTex(Song(Held));
        Assert.True(Bend(0, GuitarBendKind.PreBend, Whole).Apply(score).Success);
        foreach (var (beat, kind) in new[] { (1, second), (2, third) })
        {
            if (kind is not null)
            {
                var result = Bend(beat, kind, Whole).Apply(score);
                Assert.True(result.Success, result.Message);
            }
        }

        return score;
    }

    [Fact]
    public void ALowerBend_StartsTheReleaseAfterItAtTheNewHeight_AndUndoGivesTheSameSong()
    {
        var score = PreBent(GuitarBendKind.Release, null);

        var result = Bend(0, GuitarBendKind.Bend, Half).Apply(score);

        Assert.Equal(Changed, result.Message);
        Assert.Equal((Half, 0), (Heights(score, 1)[0], Heights(score, 1)[^1]));
        EditTestHelper.AssertUndoRestoresBytes(PreBent(GuitarBendKind.Release, null), Bend(0, GuitarBendKind.Bend, Half));
    }

    [Fact]
    public void ALowerBend_WritesEveryHoldAndTheReleaseAfterThemAgain()
    {
        var holds = PreBent(GuitarBendKind.Hold, GuitarBendKind.Hold);
        var release = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);

        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(holds).Success);
        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(release).Success);

        Assert.All(Heights(holds, 1).Concat(Heights(holds, 2)), height => Assert.Equal(Half, height));
        Assert.Equal((Half, 0), (Heights(release, 2)[0], Heights(release, 2)[^1]));
    }

    [Fact]
    public void ABendAndRelease_LeavesNoBendOnTheHeldParts()
    {
        var score = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);

        Assert.True(Bend(0, GuitarBendKind.BendAndRelease, Half).Apply(score).Success);

        Assert.Empty(Heights(score, 1));
        Assert.Empty(Heights(score, 2));
    }

    [Fact]
    public void APartWithoutABend_HandsTheHeightOn()
    {
        var score = PreBent(GuitarBendKind.Hold, GuitarBendKind.Release);
        BendSlideExclusion.ClearGuitarProBend(Part(score, 1));

        Assert.True(Bend(0, GuitarBendKind.Bend, Half).Apply(score).Success);

        Assert.Empty(Heights(score, 1));
        Assert.Equal(Half, Heights(score, 2)[0]);
    }

    [Fact]
    public void ASlide_TakesTheBendOffTheHeldPartsToo_AndUndoGivesTheSameSong()
    {
        var score = PreBent(GuitarBendKind.Release, null);

        var result = SlideCommandTests.Slide(SlideKind.OutDown, (0, 0)).Apply(score);

        Assert.EndsWith(Changed, result.Message);
        Assert.Empty(Heights(score, 1));
        EditTestHelper.AssertUndoRestoresBytes(PreBent(GuitarBendKind.Release, null), SlideCommandTests.Slide(SlideKind.OutDown, (0, 0)));
    }

    [Fact]
    public void AHeldPartThatStartsItsOwnBendFromZero_Stays()
    {
        var score = PreBent(null, null);
        Part(score, 1).BendType = BendType.Custom;
        Part(score, 1).AddBendPoint(new BendPoint(0, 0));
        Part(score, 1).AddBendPoint(new BendPoint(60, Whole));
        var own = Heights(score, 1);

        var result = Bend(0, GuitarBendKind.Bend, Half).Apply(score);

        Assert.Equal("", result.Message);
        Assert.Equal(own, Heights(score, 1));
    }
}
