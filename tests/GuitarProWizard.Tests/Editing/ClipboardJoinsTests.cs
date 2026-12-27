using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Hammer-ons, pull-offs and slides of music pasted onto a track with other strings. Places are written "fret.string", string 1 the lowest.</summary>
[Collection(AlphaTabCollection.Name)]
public class ClipboardJoinsTests
{
    private const string DropD = "e4 b3 g3 d3 a2 d2";
    private const string EbStandard = "eb4 bb3 gb3 db3 ab2 eb2";
    private const string Standard = "e4 b3 g3 d3 a2 e2";
    private const string FourStringBass = "g2 d2 a1 e1";
    private const string FiveStringBass = "g2 d2 a1 e1 b0";
    private const string SixStringBass = "c3 g2 d2 a1 e1 b0";
    private static readonly int[] Ukulele = [67, 60, 64, 69];

    [Theory]
    [InlineData(DropD, "7.4 9.4")]
    [InlineData(EbStandard, "8.4 10.4")]
    [InlineData("d4 a3 f3 c3 g2 d2", "9.4 11.4")]
    public void Paste_AHammerOnOntoOtherStrings_StaysOnItsString(string tuning, string places)
    {
        var (notes, message) = Pasted(Standard, "7.3{h} 9.3 r r", tuning);

        Assert.Equal(places, Places(notes));
        Assert.Same(notes[1], notes[0].HammerPullDestination);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_AHammerOnOnTheLoweredString_GetsOneStringForBothNotes()
    {
        var (notes, message) = Pasted(Standard, "3.6{h} 5.6 r r", DropD);

        Assert.Equal("5.1 7.1", Places(notes));
        Assert.Same(notes[1], notes[0].HammerPullDestination);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_ASlidPowerChord_KeepsBothSlides()
    {
        var (notes, message) = Pasted(Standard, "(5.6{sl} 7.5{sl}) (7.6 9.5) r r", EbStandard);

        Assert.Equal("6.1 8.2 8.1 10.2", Places(notes));
        Assert.Same(notes[2], notes[0].SlideTarget);
        Assert.Same(notes[3], notes[1].SlideTarget);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_ASlideOverABarLine_StaysOnOneString()
    {
        var (notes, message) = Pasted(Standard, "r r r 7.3{ss} | 9.3 r r r", EbStandard);

        Assert.Equal("8.4 10.4", Places(notes));
        Assert.Same(notes[1], notes[0].SlideTarget);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_AHeldNoteBeforeItsHammerOn_IsOneNoteOfTheJoin()
    {
        var (notes, _) = Pasted(Standard, "7.3 -.3{h} 9.3 r", EbStandard);

        Assert.Equal("8.4 8.4 10.4", Places(notes));
        Assert.True(notes[1].IsTieDestination);
        Assert.Same(notes[2], notes[1].HammerPullDestination);
    }

    [Fact]
    public void Paste_ANoteBetweenTwoJoinedNotes_DoesNotTakeTheirString()
    {
        // The middle note is a G3 from the low string, which the open G string of the target could play.
        var (notes, message) = Pasted(Standard, "7.3{h} 15.6 9.3 r", DropD);

        Assert.NotEqual(4, (int)notes[1].String);
        Assert.Equal("7.4 9.4", Places([notes[0], notes[2]]));
        Assert.Same(notes[2], notes[0].HammerPullDestination);
        Assert.Equal("", message);
    }

    [Theory]
    [InlineData("0.6{h} 24.6 0.6 r", "1 slide or hammer-on was")]
    [InlineData("0.6{h} 24.6 0.6{h} 24.6", "2 slides or hammer-ons were")]
    public void Paste_JoinedNotesNoStringCanHold_LoseTheMarkAndAreNamed(string bar, string counted)
    {
        var (notes, message) = Pasted(Standard, bar, DropD);

        Assert.Equal(counted + " left out, because no string holds both notes: bar 1.", message);
        Assert.All(notes, note => Assert.False(note.IsHammerPullOrigin));
        Assert.All(notes, note => Assert.Null(note.HammerPullDestination));
    }

    [Fact]
    public void Paste_OntoSevenStrings_KeepsStringsAndJoins()
    {
        var (notes, message) = Pasted(Standard, "3.6{h} 5.6 7.3{h} 9.3", "e4 b3 g3 d3 a2 e2 b1");

        Assert.Equal("3.2 5.2 7.5 9.5", Places(notes));
        Assert.Same(notes[1], notes[0].HammerPullDestination);
        Assert.Same(notes[3], notes[2].HammerPullDestination);
        Assert.Equal("", message);
    }

    [Theory]
    [InlineData(FourStringBass, "3.4{h} 5.4 2.1{sl} 4.1", FiveStringBass, "3.2 5.2 2.5 4.5")]
    [InlineData(FourStringBass, "3.4{h} 5.4 2.1{sl} 4.1", SixStringBass, "3.2 5.2 2.5 4.5")]
    [InlineData(FiveStringBass, "3.4{h} 5.4 2.1{sl} 4.1", FourStringBass, "3.1 5.1 2.4 4.4")]
    [InlineData(SixStringBass, "3.5{h} 5.5 2.2{sl} 4.2", FourStringBass, "3.1 5.1 2.4 4.4")]
    public void Paste_BetweenBassesWithMoreOrFewerStrings_KeepsEveryStringAndFret(string from, string bar, string to, string places)
    {
        var (notes, message) = Pasted(from, bar, to);

        Assert.Equal(places, Places(notes));
        Assert.Same(notes[1], notes[0].HammerPullDestination);
        Assert.Same(notes[3], notes[2].SlideTarget);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_AJoinedHarmonic_KeepsItsPlaceAndItsJoin()
    {
        var (notes, message) = Pasted(Standard, "12.3{nh ss} 14.3 r r", DropD);

        Assert.Equal("12.4 14.4", Places(notes));
        Assert.Equal(HarmonicType.Natural, notes[0].HarmonicType);
        Assert.Same(notes[1], notes[0].SlideTarget);
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_OntoTheSameStrings_PutsEveryNoteWhereItWas()
    {
        var (notes, message) = Pasted(Standard, "7.3{h} 15.6 9.3 r", Standard);

        Assert.Equal("7.4 15.1 9.4", Places(notes));
        Assert.Equal("", message);
    }

    [Fact]
    public void Paste_RefusedIntoARepeatedBar_LeavesTheSongAsItWas()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 0.6 r r r | r r r r | \\track \"B\" :4 r r r r | r r r r |";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, Ukulele, 0, TuningKeep.Sound).Apply(score).Success);
        score.Tracks[1].Staves[0].Bars[1].SimileMark = SimileMark.Simple;
        var before = EditTestHelper.SavedContent(score);

        var result = Copied(song, 1).Into(new BeatPosition(1, 0, 1, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("Bar 2: the note", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    private sealed record Copy(ClipboardContent Content)
    {
        public PasteCommand Into(BeatPosition cursor) => new(Content, cursor);
    }

    /// <summary>The first bars of the first track (four beats each), copied.</summary>
    private static Copy Copied(string song, int bars)
    {
        var items = Enumerable.Range(0, bars)
            .SelectMany(bar => Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null)))
            .ToList();
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        return new Copy(copied!);
    }

    /// <summary>
    /// The bars are copied from a track with one tuning and pasted onto a track with another: the pasted notes in order, and the message. Every pasted
    /// note sounds as copied, no two notes of a beat share a string, and Undo gives the old song back.
    /// </summary>
    private static (List<Note> Notes, string Message) Pasted(string from, string bars, string to)
    {
        int barCount = bars.Split('|').Length;
        string rests = string.Join(" | ", Enumerable.Repeat("r r r r", barCount));
        string song = $"\\title \"T\" . \\track \"A\" \\tuning {from} :4 {bars} | \\track \"B\" \\tuning {to} :4 {rests} |";
        var copy = Copied(song, barCount);
        var cursor = new BeatPosition(1, 0, 0, 0, 0);
        var score = TestSongs.FromAlphaTex(song);

        var result = copy.Into(cursor).Apply(score);

        Assert.True(result.Success, result.Message);
        var beats = BeatsOf(score, 1, barCount);
        Assert.Equal(PitchesOf(BeatsOf(score, 0, barCount)), PitchesOf(beats));
        Assert.All(beats, beat => Assert.Equal(beat.Notes.Count, beat.Notes.Select(note => note.String).Distinct().Count()));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), copy.Into(cursor));
        return (beats.SelectMany(beat => beat.Notes).ToList(), result.Message);
    }

    private static List<Beat> BeatsOf(Score score, int track, int bars) =>
        score.Tracks[track].Staves[0].Bars.Take(bars).SelectMany(bar => bar.Voices[0].Beats).ToList();

    private static List<int> PitchesOf(List<Beat> beats) => beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();

    private static string Places(List<Note> notes) => string.Join(" ", notes.Select(note => $"{note.Fret}.{note.String}"));
}
