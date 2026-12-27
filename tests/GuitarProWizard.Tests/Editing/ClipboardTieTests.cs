using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A held note whose two parts are both copied stays one held note.</summary>
public class ClipboardTieTests
{
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    private static SelectedItem Whole(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static List<SelectedItem> WholeBar(int bar) => Enumerable.Range(0, 4).Select(beat => Whole(bar, beat)).ToList();

    private static Beat BeatAt(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    /// <summary>Pastes into a fresh song, proves the save and Undo, and returns a song with the paste.</summary>
    private static Score ProvePaste(string bars, List<SelectedItem> items, BeatPosition cursor, string expectedBars)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Song(bars)), items, out string problem);
        Assert.Equal("", problem);
        AssertProven(Song(bars), () => new PasteCommand(copied!, cursor), expectedBars);
        var score = TestSongs.FromAlphaTex(Song(bars));
        Assert.True(new PasteCommand(copied!, cursor).Apply(score).Success);
        return score;
    }

    [Fact]
    public void Paste_OfANoteTiedInsideABar_KeepsTheTie()
    {
        var score = ProvePaste("1.6 -.6 3.6 4.6 | r r r r |", [Whole(0, 0), Whole(0, 1)], new BeatPosition(0, 0, 1, 0, 0),
            "1.6 -.6 3.6 4.6 | 1.6 -.6 r r |");

        Assert.True(BeatAt(score, 0, 1, 1).Notes[0].IsTieDestination);
    }

    [Fact]
    public void Paste_OfANoteTiedOverABarLine_KeepsTheTie()
    {
        var score = ProvePaste("3.6 3.6 3.6 1.6 | -.6 r r r | r r r r | r r r r |", [.. WholeBar(0), .. WholeBar(1)], new BeatPosition(0, 0, 2, 0, 0),
            "3.6 3.6 3.6 1.6 | -.6 r r r | 3.6 3.6 3.6 1.6 | -.6 r r r |");

        Assert.True(BeatAt(score, 0, 3, 0).Notes[0].IsTieDestination);
    }

    [Fact]
    public void Paste_OfATieOntoAnotherTuning_PutsTheHeldNoteOnTheStringOfTheNoteBefore()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 (5.5 2.4) -.5 r r | \\track \"B\" :4 r r r r |";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, DropD, 0, TuningKeep.Sound).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(score, [Whole(0, 0), Whole(0, 1)], out _);
        var command = new PasteCommand(copied!, new BeatPosition(1, 0, 0, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        var held = Assert.Single(BeatAt(score, 1, 0, 1).Notes);
        Assert.True(held.IsTieDestination);
        Assert.Equal(50, (int)held.RealValue);
        Assert.Equal(held.String, BeatAt(score, 1, 0, 0).Notes.Single(note => (int)note.RealValue == 50).String);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_ThatStartsOnTheSecondNoteOfATie_WritesANewNote()
    {
        var score = ProvePaste("1.6 -.6 3.6 4.6 | r r r r |", [Whole(0, 1)], new BeatPosition(0, 0, 1, 0, 0), "1.6 -.6 3.6 4.6 | 1.6 r r r |");

        Assert.False(BeatAt(score, 0, 1, 0).Notes[0].IsTieDestination);
    }

    [Fact]
    public void Paste_ByTime_OfATieOverABarLine_CopiedFromBeatFour_KeepsTheTwoPartsTogether()
    {
        // Copied from beat 4 and pasted at beat 1, the passage goes by time: the second part follows the first and stays held.
        var score = ProvePaste("3.6 3.6 3.6 1.6 | -.6 r r r | r r r 5.6 | r r r r |", [Whole(0, 3), Whole(1, 0)], new BeatPosition(0, 0, 2, 0, 0),
            "3.6 3.6 3.6 1.6 | -.6 r r r | 1.6 -.6 r 5.6 | r r r r |");

        Assert.True(BeatAt(score, 0, 2, 1).Notes[0].IsTieDestination);
    }

    // A tie that reaches into or out of the music pasted over is taken off; the old notes are replaced anyway.
    [Theory]
    [InlineData("1.6 1.6 1.6 1.6 | 5.6 -.6 7.6 7.6 |", 1, 0, "1.6 1.6 1.6 1.6 | 1.6 5.6 7.6 7.6 |")]
    [InlineData("1.6 1.6 1.6 1.6 | 5.6 -.6 7.6 7.6 |", 1, 1, "1.6 1.6 1.6 1.6 | 5.6 1.6 7.6 7.6 |")]
    [InlineData("1.6 1.6 1.6 5.6 | -.6 7.6 7.6 7.6 |", 0, 3, "1.6 1.6 1.6 1.6 | 5.6 7.6 7.6 7.6 |")]
    [InlineData("1.6 1.6 1.6 5.6 | -.6 7.6 7.6 7.6 |", 1, 0, "1.6 1.6 1.6 5.6 | 1.6 7.6 7.6 7.6 |")]
    [InlineData("1.6 1.6 1.6 1.6 | 5.6 -.6 -.6 -.6 |", 1, 1, "1.6 1.6 1.6 1.6 | 5.6 1.6 5.6 -.6 |")]
    public void Paste_OverATiedNote_TakesTheTieOffAndUndoPutsItBack(string bars, int bar, int beat, string expectedBars)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Song(bars)), [Whole(0, 0)], out string problem);
        Assert.Equal("", problem);
        var cursor = new BeatPosition(0, 0, bar, 0, beat);

        AssertProven(Song(bars), () => new PasteCommand(copied!, cursor), expectedBars);
        var score = TestSongs.FromAlphaTex(Song(bars));
        EditTestHelper.AssertUndoAndRedo(score, new PasteCommand(copied!, cursor));
        Assert.True(new PasteCommand(copied!, cursor).Apply(score).Success);
        Assert.Equal(EditTestHelper.TieLinks(TestSongs.FromAlphaTex(Song(expectedBars))), EditTestHelper.TieLinks(score));
    }

    [Fact]
    public void Paste_OfASilentBarOverATiedNote_TakesTheTieOff()
    {
        const string bars = "1.6 1.6 1.6 1.6 | r.1 | :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 5.6 | -.6 r r r |";
        var score = TestSongs.FromAlphaTex(Song(bars));
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 1);
        var copied = ClipboardContent.Copy(score, selection.Items, out string problem);
        Assert.Equal("", problem);
        var cursor = new BeatPosition(0, 0, 2, 0, 0);

        AssertProven(Song(bars), () => new PasteCommand(copied!, cursor), "1.6 1.6 1.6 1.6 | r.1 | :4 1.6 1.6 1.6 1.6 | r.1 | :4 5.6 r r r |");
        EditTestHelper.AssertUndoAndRedo(score, new PasteCommand(copied!, cursor));
    }
}
