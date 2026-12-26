using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R5-U03-001: a command that uses up a rest keeps its text, chord name and lyrics, or says what goes.</summary>
[Collection(AlphaTabCollection.Name)]
public class RestMarksTests
{
    private const string RestSecond = "0.6 r 3.6 5.6 | 0.6.1 |";

    private static IList<Beat> Beats(Score score, int track = 0, int bar = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats;

    private static void Mark(Beat beat, string text = "here", string chord = "G", string syllable = "la")
    {
        beat.Voice.Bar.Staff.AddChord(chord, new Chord { Name = chord, ShowDiagram = false });
        beat.Text = text;
        beat.ChordId = chord;
        beat.Lyrics = [syllable];
    }

    private static Score Marked(string bars, int restBeat)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        Mark(Beats(score)[restBeat]);
        return score;
    }

    private static void AssertHasMarks(Beat beat)
    {
        Assert.Equal("here", beat.Text);
        Assert.Equal("G", beat.ChordId);
        Assert.Equal(["la"], beat.Lyrics!);
    }

    private static string NowOn(string place) =>
        $"The text \"here\" now stands on {place}. The chord name \"G\" now stands on {place}. The lyrics \"la\" now stand on {place}.";

    private static EditResult ProveUndoThenApply(Score score, Func<IEditCommand> command)
    {
        EditTestHelper.AssertUndoRestoresBytes(score, command());
        var result = command().Apply(score);
        Assert.True(result.Success, result.Message);
        return result;
    }

    [Theory]
    [InlineData((int)Duration.Half)]
    [InlineData((int)Duration.Whole)]
    public void ALongerNote_WithRestsEnoughOrPushingTheMusicOn_TakesTheMarksOfTheRestItUsesUp(int length)
    {
        var score = Marked(RestSecond, 1);

        var result = ProveUndoThenApply(score, () => new SetLengthCommand([Beat(0, 0)], (Duration)length));

        AssertHasMarks(Beats(score)[0]);
        Assert.Equal(NowOn("the longer note"), result.Message);
    }

    [Fact]
    public void ALongerNoteWithItsOwnMarks_KeepsThem_AndTheMessageNamesWhatWentWithTheRest()
    {
        var score = Marked(RestSecond, 1);
        Mark(Beats(score)[0], "first", "C", "do");

        var result = ProveUndoThenApply(score, () => new SetLengthCommand([Beat(0, 0)], Duration.Half));

        Assert.Equal("first", Beats(score)[0].Text);
        Assert.Equal(
            "The text \"here\" was removed with the rest. The chord name \"G\" was removed with the rest. The lyrics \"la\" were removed with the rest.",
            result.Message);
    }

    [Fact]
    public void ARestCutAtTheBarLineByAPush_KeepsItsMarksWhereItBegins()
    {
        var score = Marked("0.6 3.6 r.2 | 0.6.1 |", 2);

        var result = ProveUndoThenApply(score, () => new SetLengthCommand([Beat(0, 0)], Duration.Half));

        Assert.Empty(Beats(score)[2].Notes);
        AssertHasMarks(Beats(score)[2]);
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void ANewLengthForTwoRests_GivesTheMarksOfTheSecondToTheLongerRest()
    {
        var score = Marked("r r 3.6 5.6 |", 1);

        var result = ProveUndoThenApply(score, () => new SetLengthCommand([Beat(0, 0), Beat(0, 1)], Duration.Half));

        AssertHasMarks(Beats(score)[0]);
        Assert.Equal(NowOn("the longer rest"), result.Message);
    }

    [Fact]
    public void ANoteTypedOnADeletedRest_KeepsItsMarks()
    {
        var score = Marked(RestSecond, 1);
        Assert.True(DeleteBeatsCommand.LeaveSpace([Beat(0, 1)]).Apply(score).Success);

        var result = ProveUndoThenApply(score, () => new UseEmptySpaceCommand(Beat(0, 1), Duration.Quarter));

        AssertHasMarks(Beats(score)[1]);
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void LengthenIntoGaps_CutsTheNoteIntoTiedPiecesAtARestWithMarks()
    {
        var score = Marked(RestSecond, 1);

        var result = ProveUndoThenApply(score, () => new LengthenIntoGapsCommand([new SelectedItem(Beat(0, 0), null)]));

        Assert.Equal(4, Beats(score).Count);
        Assert.True(Beats(score)[1].Notes[0].IsTieDestination);
        AssertHasMarks(Beats(score)[1]);
        Assert.Equal("", result.Message);
    }

    [Fact]
    public void CloseGaps_GivesTheMarksToTheBeatThatFollowed_AndSaysSo()
    {
        var score = Marked(RestSecond, 1);
        SelectedItem[] items = [new(Beat(0, 0), null), new(Beat(0, 2), null)];

        var result = ProveUndoThenApply(score, () => new CloseGapsCommand(items));

        Assert.Equal(3, (int)Beats(score)[1].Notes[0].Fret);
        AssertHasMarks(Beats(score)[1]);
        Assert.Contains(NowOn("the following beat"), result.Message);
    }

    [Fact]
    public void SplitBar_TheFirstPieceOfACutRestKeepsItsMarks()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" r.1 |");
        Mark(Beats(score, track: 1)[0]);

        ProveUndoThenApply(score, () => new SplitBarCommand(Beat(0, 2)));

        AssertHasMarks(Beats(score, track: 1)[0]);
    }
}
