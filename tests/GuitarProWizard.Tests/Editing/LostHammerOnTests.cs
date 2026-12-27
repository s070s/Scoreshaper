using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Deleting the note a hammer-on or pull-off leads to takes the mark off, says so, and never joins it to a later note (R6-G08-005).</summary>
[Collection(AlphaTabCollection.Name)]
public class LostHammerOnTests
{
    private const string Sentence = "Dropped 1 slide or hammer-on that lost its next note.";

    // The number alphaTab gives the third string of six (it counts from the lowest).
    private const int GString = 4;

    private static Score Song(string bars) => TestSongs.FromAlphaTex($"\\title \"T\" . :4 {bars}");

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static SelectedItem OneNote(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), GString);

    private static SelectedItem WholeBeat(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    /// <summary>Deletes, checks the message and the mark of the first note, then Undo and Redo against the bytes before and after.</summary>
    private static Score AssertMarkDroppedAndNamed(string bars, IEditCommand command, int originBar, int originBeat)
    {
        var score = Song(bars);
        var history = new EditHistory(score);
        Assert.True(BeatOf(score, originBar, originBeat).Notes[0].IsHammerPullOrigin);
        var before = EditTestHelper.SavedContent(score);

        var result = history.Do(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Sentence, result.Message);
        var origin = BeatOf(score, originBar, originBeat).Notes[0];
        Assert.False(origin.IsHammerPullOrigin);
        Assert.Null(origin.HammerPullDestination);
        var after = EditTestHelper.SavedContent(score);

        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        return score;
    }

    [Theory]
    [InlineData("5.3{h} 7.3 5.1 r |")]
    [InlineData("5.3{h} 7.3 5.1 r | 12.3 r r r |")]
    public void DeletingTheSecondNote_DropsTheMark_ALaterNoteOnTheStringNeverTakesItsPlace(string bars) =>
        AssertMarkDroppedAndNamed(bars, new DeleteSelectionCommand([OneNote(0, 1)]), 0, 0);

    [Fact]
    public void RemoveNote_SaysItToo() =>
        AssertMarkDroppedAndNamed("5.3{h} 7.3 5.1 r | 12.3 r r r |", new RemoveNoteCommand(new BeatPosition(0, 0, 0, 0, 1), GString), 0, 0);

    [Fact]
    public void DeletingTheMiddleOfFiveSevenFive_CountsOnlyTheNoteThatStays()
    {
        var score = AssertMarkDroppedAndNamed("5.3{h} 7.3{h} 5.3 r |", new DeleteSelectionCommand([OneNote(0, 1)]), 0, 0);

        Assert.True(BeatOf(score, 0, 1).Notes[0].IsHammerPullOrigin);
    }

    [Fact]
    public void ATargetInTheNextBar_IsFoundInTheBarBefore() =>
        AssertMarkDroppedAndNamed("r r r 5.3{h} | 7.3 r r r | 12.3 r r r |", new DeleteSelectionCommand([OneNote(1, 0)]), 0, 3);

    [Fact]
    public void DeletingTheWholeBeat_DropsTheMarkToo() =>
        AssertMarkDroppedAndNamed("5.3{h} 7.3 12.3 r |", new DeleteSelectionCommand([WholeBeat(0, 1)]), 0, 0);

    [Fact]
    public void WhenTheFirstNoteIsDeletedToo_NothingIsSaid()
    {
        var score = Song("5.3{h} 7.3 5.1 r |");

        var result = new DeleteSelectionCommand([WholeBeat(0, 0), WholeBeat(0, 1)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void ADeleteWithoutSuchAMark_SaysNothing()
    {
        var score = Song("5.3 7.3 5.1 r |");

        var result = new DeleteSelectionCommand([OneNote(0, 1)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
    }
}
