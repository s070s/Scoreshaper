using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Music of a track that comes in later than the paste's start may be pasted into a rest; a held note refuses it, naming the track.</summary>
public class ClipboardLateStartTests
{
    private const string Header = "\\title \"T\" . ";

    private static string Song(string first, string second) => Header + "\\track \"A\" :4 " + first + " \\track \"B\" :4 " + second;

    private static SelectedItem Whole(int track, int beat) => new(new BeatPosition(track, 0, 0, 0, beat), null);

    private static PasteCommand PasteOf(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, cursor);
    }

    /// <summary>Pastes into the song (Undo and Redo checked first) and gives bar 2 of track B as "fret or r/length".</summary>
    private static List<string> SecondTrackAfterPaste(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        Score score = TestSongs.FromAlphaTex(song);
        var paste = PasteOf(song, items, cursor);
        EditTestHelper.AssertUndoAndRedo(score, paste);

        var result = paste.Apply(score);

        Assert.True(result.Success, result.Message);
        var beats = score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats;
        return beats.Select(beat => $"{(beat.Notes.Count == 0 ? "r" : $"{beat.Notes[0].Fret}")}/{(int)beat.Duration}").ToList();
    }

    [Fact]
    public void Paste_OfATrackThatComesInLater_IntoAnEmptyBar_PutsRestsBeforeIt()
    {
        string song = Song("1.6 2.6 3.6 4.6 | r.1 |", "r 5.6 6.6 7.6 | r.1 |");
        var items = new List<SelectedItem>([Whole(0, 0), Whole(0, 1), Whole(0, 2), Whole(0, 3), Whole(1, 1), Whole(1, 2), Whole(1, 3)]);

        Assert.Equal(["r/4", "5/4", "6/4", "7/4"], SecondTrackAfterPaste(song, items, new BeatPosition(0, 0, 1, 0, 0)));
    }

    [Fact]
    public void Paste_FromBeatThree_OverAWholeRest_CutsTheRestThere()
    {
        string song = Song("1.6 2.6 3.6 4.6 | 7.6 7.6 7.6 7.6 |", "5.6 6.6 7.6 8.6 | r.1 |");
        var items = new List<SelectedItem>([Whole(0, 2), Whole(0, 3), Whole(1, 2), Whole(1, 3)]);

        Assert.Equal(["r/2", "7/4", "8/4"], SecondTrackAfterPaste(song, items, new BeatPosition(0, 0, 1, 0, 2)));
    }

    [Fact]
    public void Paste_FromBeatThree_OverAWholeNote_IsRefusedNamingTheTrack()
    {
        string song = Song("1.6 2.6 3.6 4.6 | 7.6 7.6 7.6 7.6 |", "5.6 6.6 7.6 8.6 | 0.6.1 |");
        var items = new List<SelectedItem>([Whole(0, 2), Whole(0, 3), Whole(1, 2), Whole(1, 3)]);

        NoteCommandTests.AssertRefused(song, PasteOf(song, items, new BeatPosition(0, 0, 1, 0, 2)),
            "Track 2, bar 2: a longer note is still sounding there. Shorten it or paste at its start.");
    }
}
