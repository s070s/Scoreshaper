using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ClipboardTests
{
    private const string FourQuarters = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
    private const string Chords = "\\title \"T\" . :4 (0.6 2.5) 3.6 5.6 0.6 | 7.6 7.6 7.6 7.6 |";

    private static SelectedItem Whole(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    [Fact]
    public void Copy_KeepsTheSelectedBeatsAcrossBars()
    {
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 1), Whole(1, 0) };

        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Chords), items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal((1, 2, 3), (copied!.TrackCount, copied.BarCount, copied.BeatCount));
    }

    [Fact]
    public void Copy_WithNothingSelected_GivesNoClipboardAndAPlainSentence()
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(FourQuarters), [], out string problem);

        Assert.Null(copied);
        Assert.Equal("Select notes or rests to copy first.", problem);
    }

    [Fact]
    public void Cut_LeavesRestsKeepsTheCopyAndUndoGivesTheSongBack()
    {
        var items = new List<SelectedItem> { Whole(0, 1), Whole(0, 2) };
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(FourQuarters), new CutCommand(items), Song("0.6.4 r.4 r.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourQuarters), new CutCommand(items));

        var cut = new CutCommand(items);
        Assert.Null(cut.Clipboard);
        Assert.True(cut.Apply(TestSongs.FromAlphaTex(FourQuarters)).Success);
        Assert.Equal(2, cut.Clipboard!.BeatCount);
    }

    [Fact]
    public void Delete_TurnsBeatsIntoRestsAndTakesSingleNotesOutOfChords()
    {
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 2) };

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Chords), new DeleteSelectionCommand(items), Song("2.5 3.6 r 0.6 | 7.6 7.6 7.6 7.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Chords), new DeleteSelectionCommand(items));
    }
}
