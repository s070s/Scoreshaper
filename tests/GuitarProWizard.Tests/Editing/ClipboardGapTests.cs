using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Copied notes keep their distance in time, also when they do not follow each other directly.</summary>
public class ClipboardGapTests
{
    private static SelectedItem Whole(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static void ProvePaste(string bars, List<SelectedItem> items, BeatPosition cursor, string expectedBars)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Song(bars)), items, out string problem);
        Assert.Equal("", problem);
        AssertProven(Song(bars), () => new PasteCommand(copied!, cursor), expectedBars);
    }

    [Fact]
    public void Paste_OfBeatsOneAndThree_KeepsTheQuarterBetweenThem()
    {
        ProvePaste("0.6 2.6 3.6 5.6 | 7.6 7.6 7.6 7.6 |", [Whole(0, 0), Whole(0, 2)], new BeatPosition(0, 0, 1, 0, 0),
            "0.6 2.6 3.6 5.6 | 0.6 r 3.6 7.6 |");
    }

    [Fact]
    public void Paste_OfABoxOverNoteRestNote_KeepsTheRest()
    {
        // The box (and the piano roll's copy) takes the notes only, never the rests.
        const string bars = "0.6 r 3.6 r | r r r r |";
        var selection = new Selection();
        selection.SelectRectangle(TestSongs.FromAlphaTex(Song(bars)), new SelectionRectangle(0, 0, 0, 0, 0, 3, 1, 6));

        ProvePaste(bars, [.. selection.Items], new BeatPosition(0, 0, 1, 0, 0), "0.6 r 3.6 r | 0.6 r 3.6 r |");
    }

    [Fact]
    public void Paste_OfALaterBarThatStartsOnBeatTwo_KeepsItOnBeatTwo()
    {
        ProvePaste("0.6 2.6 3.6 5.6 | r 7.6 r r | r r r r | 1.6 1.6 1.6 1.6 |",
            [Whole(0, 0), Whole(0, 1), Whole(0, 2), Whole(0, 3), Whole(1, 1)], new BeatPosition(0, 0, 2, 0, 0),
            "0.6 2.6 3.6 5.6 | r 7.6 r r | 0.6 2.6 3.6 5.6 | r 7.6 1.6 1.6 |");
    }

    [Fact]
    public void Paste_OfNotesAroundASkippedTripletNote_KeepsTheTriplet()
    {
        ProvePaste("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.4 5.6 5.6 | r r r r |", [Whole(0, 0), Whole(0, 2)], new BeatPosition(0, 0, 1, 0, 0),
            "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 5.6.4 5.6 5.6 | 0.6.8{tu 3} r.8{tu 3} 3.6.8{tu 3} r.4 r r |");
    }

    [Fact]
    public void CopyAndPaste_OfGraceNotesChosenAfterTheirNote_GiveThemInTheirOrder()
    {
        // Ctrl and click chose the note first, then the second grace note, then the first.
        ProvePaste("0.6 2.6 1.6.8{gr} 4.6.8{gr} 3.6.4 0.6 | r r r r |", [Whole(0, 4), Whole(0, 3), Whole(0, 2)], new BeatPosition(0, 0, 1, 0, 0),
            "0.6 2.6 1.6.8{gr} 4.6.8{gr} 3.6.4 0.6 | 1.6.8{gr} 4.6.8{gr} 3.6.4 r r r |");
    }

    [Fact]
    public void CutAndPaste_OfGraceNotesChosenAfterTheirNote_GiveThemInTheirOrder()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 4.6.8{gr} 3.6.4 0.6 |"));
        var notes = EditTestHelper.NoteFacts(score);
        var cut = new CutCommand([Whole(0, 4), Whole(0, 3), Whole(0, 2)]);
        Assert.True(cut.Apply(score).Success);

        var result = new PasteCommand(cut.Clipboard!, new BeatPosition(0, 0, 0, 0, 2)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(notes, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Paste_OfTwoQuartersWithoutTheGraceNoteBetween_HasNoRest()
    {
        ProvePaste("0.6 1.6.8{gr} 3.6.4 5.6 5.6 | r r r r |", [Whole(0, 0), Whole(0, 2)], new BeatPosition(0, 0, 1, 0, 0),
            "0.6 1.6.8{gr} 3.6.4 5.6 5.6 | 0.6 3.6 r r |");
    }
}
