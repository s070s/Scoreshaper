using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class TieAdviceTests
{
    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    [Fact]
    public void TheAdviceForTiesAndTuplets_NeverAsksToSelectMore()
    {
        Assert.Equal("Untie them first (L).", SkipRules.FixFor(SkipReason.Tied));
        Assert.Equal("Make its notes plain first (the tuplet button again).", SkipRules.FixFor(SkipReason.Tuplet));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 5.6 -.6 r r |", 2)]
    [InlineData("\\title \"T\" . :8 5.6{tu 3} 6.6{tu 3} 7.6{tu 3} :4 r r r |", 3)]
    public void SplitNotesAndHarmonic_OnAWholeSelectedGroup_DoNotAskToSelectIt(string song, int beats)
    {
        var score = TestSongs.FromAlphaTex(song);
        var items = Enumerable.Range(0, beats).Select(beat => new SelectedItem(At(beat), null)).ToList();
        var report = new SkipReport();
        report.Add(BeatAt(score, 0), SkipRules.CutReasonFor(BeatAt(score, 0))!.Value);

        var harmonic = new HarmonicCommand(items, HarmonicType.Natural).Apply(score);

        Assert.DoesNotContain("Select", report.Sentence());
        Assert.DoesNotContain("Select the whole", harmonic.Message);
        Assert.DoesNotContain("Select both", harmonic.Message);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void APitchTool_AsksToSelectTheTie_OnlyWhenPartOfItIsSelected(int beats, bool asks)
    {
        // The held E cannot go lower, so the tie is left out when it is selected whole, too.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 -.6 5.6 r |");
        var items = Enumerable.Range(0, beats).Select(beat => new SelectedItem(At(beat), null)).Append(new SelectedItem(At(2), null)).ToList();

        var result = new TransposeNotesCommand(items, -3).Apply(score);

        Assert.Equal(asks, result.Message.Contains("Or select every note of the tie.", StringComparison.Ordinal));
    }
}
