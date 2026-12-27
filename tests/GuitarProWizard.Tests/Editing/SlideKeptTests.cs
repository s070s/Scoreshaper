using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class SlideKeptTests
{
    private static Beat BeatAt(Score score, int beat, int bar = 0, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static BeatPosition At(int beat, int bar = 0) => new(0, 0, bar, 0, beat);

    private const string FallBeforeARest = "\\title \"T\" . :4 3.6{sod} r 5.6 r |";

    private static List<SelectedItem> Items(params int[] beats) => [.. beats.Select(beat => new SelectedItem(At(beat), null))];

    private static void AssertKept(Score score, IEditCommand command)
    {
        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("Dropped", result.Message);
        Assert.Equal(SlideOutType.OutDown, BeatAt(score, 0).Notes[0].SlideOutType);
    }

    [Fact]
    public void LengthenCloseAndArrange_KeepASlideThatLeadsNowhere()
    {
        AssertKept(TestSongs.FromAlphaTex(FallBeforeARest), new LengthenIntoGapsCommand(Items(0, 1, 2, 3)));
        AssertKept(TestSongs.FromAlphaTex(FallBeforeARest), new CloseGapsCommand(Items(0, 1, 2, 3)));
        AssertKept(TestSongs.FromAlphaTex(FallBeforeARest), new ArrangeIntoBarsCommand(Items(0, 1, 2, 3)));
    }

    [Fact]
    public void TheUnselectedNoteBeforeADisplacedRange_KeepsItsFall() =>
        AssertKept(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6{sod} r 5.6 7.6 |"), new DisplaceCommand(Items(2, 3), 960, DisplaceEdge.Wrap));
}
