using System.Globalization;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A paste over or with tuplets leaves every bar full: it completes a copied group with rests of its tuplet, or says why it cannot.</summary>
public class ClipboardTupletTests
{
    private const string PartAtCursor = "Bar 2: the paste would leave part of a tuplet at the cursor, so nothing was pasted.";

    private static SelectedItem Whole(int bar, int beat, int track = 0) => new(new BeatPosition(track, 0, bar, 0, beat), null);

    private static PasteCommand PasteOf(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, cursor);
    }

    private static void ProvePaste(string bars, List<SelectedItem> items, BeatPosition cursor, string expectedBars) =>
        AssertProven(Song(bars), () => PasteOf(Song(bars), items, cursor), expectedBars);

    /// <summary>The first <paramref name="count"/> notes of a tuplet of <paramref name="notes"/>, all of one length, frets 1 up.</summary>
    private static string Group(int notes, int length, int count)
    {
        // A septuplet fits into the time of four notes; 9, 11 and 13 notes into that of eight.
        int inTimeOf = notes == 7 ? 4 : 8;
        return string.Join(" ", Enumerable.Range(1, count).Select(fret => string.Create(CultureInfo.InvariantCulture, $"{fret}.6.{length}{{tu ({notes} {inTimeOf})}}")));
    }

    private static List<SelectedItem> FirstBeats(int count) => Enumerable.Range(0, count).Select(beat => Whole(0, beat)).ToList();

    [Fact]
    public void Paste_OfOneTripletNoteOnAQuarter_CompletesTheTripletWithRests()
    {
        ProvePaste("0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.4 r r | 7.6.4 7.6 7.6 7.6 |", [Whole(0, 0)], new BeatPosition(0, 0, 1, 0, 0),
            "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.4 r r | 0.6.8{tu 3} r.8{tu 3} r.8{tu 3} 7.6.4 7.6 7.6 |");
    }

    [Fact]
    public void Paste_OfAPlainEighthOverTwoTripletNotes_IsRefused()
    {
        const string bars = "1.6.8 r.8 r.4 r r | 7.6.8{tu 3} 7.6.8{tu 3} 7.6.8{tu 3} 7.6.4 7.6 7.6 |";

        AssertRefused(Song(bars), PasteOf(Song(bars), [Whole(0, 0)], new BeatPosition(0, 0, 1, 0, 1)), PartAtCursor);
    }

    [Fact]
    public void Paste_OfAWholeTripletOnTwoEighths_GoesInWithoutRests()
    {
        ProvePaste("1.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.4 r r | 7.6.8 7.6.8 7.6.4 7.6 7.6 |", FirstBeats(3), new BeatPosition(0, 0, 1, 0, 0),
            "1.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} r.4 r r | 1.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 7.6.4 7.6 7.6 |");
    }

    [Theory]
    [InlineData(7, 16)]
    [InlineData(9, 32)]
    [InlineData(11, 32)]
    [InlineData(13, 32)]
    public void Paste_OfAWholeGroupOnAQuarter_GoesInWithoutRests(int notes, int length)
    {
        string group = Group(notes, length, notes);
        string bars = $"{group} r.4 r r | 7.6.4 7.6 7.6 7.6 |";
        var score = TestSongs.FromAlphaTex(Song(bars));

        var result = PasteOf(Song(bars), FirstBeats(notes), new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        ProvePaste(bars, FirstBeats(notes), new BeatPosition(0, 0, 1, 0, 0), $"{group} r.4 r r | {group} 7.6.4 7.6 7.6 |");
    }

    [Fact]
    public void Paste_OfAWholeSeptupletOfEighthsOnAHalfNote_GoesInWithoutRests()
    {
        string group = Group(7, 8, 7);

        ProvePaste($"{group} r.2 | 7.6.2 7.6.2 |", FirstBeats(7), new BeatPosition(0, 0, 1, 0, 0), $"{group} r.2 | {group} 7.6.2 |");
    }

    [Fact]
    public void Paste_OfOneNoteOfASeptupletOnAQuarter_CompletesItWithSixRests()
    {
        string source = Group(7, 16, 7) + " r.4 r r";
        string rests = string.Join(" ", Enumerable.Repeat("r.16{tu 7}", 6));

        ProvePaste($"{source} | 7.6.4 7.6 7.6 7.6 |", [Whole(0, 0)], new BeatPosition(0, 0, 1, 0, 0), $"{source} | 1.6.16{{tu 7}} {rests} 7.6.4 7.6 7.6 |");
    }

    [Fact]
    public void Paste_OfAPlainQuarterOverAWholeGroupOfNine_TakesOnlyTheNineNotes()
    {
        string group = Group(9, 32, 9);

        ProvePaste($"8.6.4 r r r | {group} 5.6.4 r r |", [Whole(0, 0)], new BeatPosition(0, 0, 1, 0, 0), "8.6.4 r r r | 8.6.4 5.6.4 r r |");
    }

    [Theory]
    [InlineData(7, 16, 2)]
    [InlineData(7, 8, 1)]
    [InlineData(9, 16, 1)]
    [InlineData(11, 16, 1)]
    [InlineData(13, 16, 1)]
    public void Paste_OfFourEighthsOverAHalfBarOfGroups_LeavesTheNoteAfterThem(int notes, int length, int groups)
    {
        string half = string.Join(" ", Enumerable.Repeat(Group(notes, length, notes), groups));
        const string eighths = "1.5.8 2.5.8 3.5.8 4.5.8";

        ProvePaste($"{eighths} r.2 | {half} 5.6.4 r.4 |", FirstBeats(4), new BeatPosition(0, 0, 1, 0, 0), $"{eighths} r.2 | {eighths} 5.6.4 r.4 |");
    }

    [Fact]
    public void Paste_OnBeatTwo_AfterASeptupletInOneOfTheTracks_FindsTheBeatInBoth()
    {
        string group = Group(7, 16, 7);
        string song = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 r r | " + group + " 7.6.4 7.6 7.6 | r.4 r r r | "
            + "\\track \"B\" :4 3.6 4.6 r r | 7.6.4 7.6 7.6 7.6 | r.4 r r r |";
        var score = TestSongs.FromAlphaTex(song);
        var onBeatTwo = PasteOf(song, [Whole(0, 0), Whole(0, 0, 1)], new BeatPosition(0, 0, 1, 0, 7));
        var first = onBeatTwo.Apply(score);
        Assert.True(first.Success, first.Message);

        // And from there into a plain bar: both tracks start together.
        var copied = ClipboardContent.Copy(score, [Whole(1, 7), Whole(1, 1, 1)], out _);
        var result = new PasteCommand(copied!, new BeatPosition(0, 0, 2, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, (int)score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0].Fret);
        Assert.Equal(3, (int)score.Tracks[1].Staves[0].Bars[2].Voices[0].Beats[0].Notes[0].Fret);
    }
}
