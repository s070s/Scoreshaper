using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>A song exported as a text tab and read again gives back the same strings, frets and rhythm, note by note, where the text can carry them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabRoundTripTests
{
    private const string Header = "\\title \"R\" . ";

    private static Score ThroughText(Score score)
    {
        string text = TextTabWriter.Write(score.Tracks[0]).Text;
        var read = TextTabReader.Read(TextTabWriter.ToBytes(text), "R");
        Assert.Equal("", read.Message);
        Assert.Equal(0, read.IgnoredLines);
        return read.Score!;
    }

    /// <summary>Every beat with a new note: its bar, start, length, and each note as "string.fret" with its marks.</summary>
    private static List<string> Notes(Score score) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.Where(beat => beat.Notes.Any(note => !note.IsTieDestination))
            .Select(beat => $"{bar.Index}@{beat.PlaybackStart}+{beat.PlaybackDuration}: " + string.Join(" ", beat.Notes.OrderBy(note => note.String).Select(Describe)))),
    ];

    private static string Describe(Note note) =>
        $"{(int)note.String}.{(note.IsDead ? "x" : (int)note.Fret)}{(note.IsGhost ? "g" : "")}{(note.IsHammerPullOrigin ? "h" : "")}{(note.BendPoints is { Count: > 0 } ? "b" : "")}"
        + $"{(note.Vibrato != VibratoType.None ? "v" : "")}{(note.SlideOutType != SlideOutType.None ? "s" : "")}{(note.SlideInType != SlideInType.None ? "i" : "")}";

    private static List<int> Tuning(Score score) => [.. score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch)];

    [Fact]
    public void RoundTrip_NotesChordsTwoDigitFretsAndEveryLengthFromAnEighthToAWholeNote()
    {
        var score = TestSongs.FromAlphaTex(Header
            + ":4 (3.5 2.4 0.3) 5.6 :8 7.6 12.6 :4 (5.1 3.2) | "
            + ":2 5.6 :4 7.6 :8 8.6 9.6 | "
            + ":1 0.6 | "
            + "5.6.4 {d} 7.6.8 3.6.2 | "
            + ":8 (14.1 12.2) 15.3 17.4 19.5 20.6 22.1 24.2 3.6 |");

        var read = ThroughText(score);

        Assert.Equal(Notes(score), Notes(read));
        Assert.Equal(5, read.MasterBars.Count);
        Assert.Equal(Tuning(score), Tuning(read));
        Assert.All(read.MasterBars, masterBar => Assert.Equal((4, 4), ((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator)));
    }

    [Fact]
    public void RoundTrip_EveryMark_IsKept()
    {
        var score = TestSongs.FromAlphaTex(Header
            + ":8 5.6{h} 7.6 7.6{h} 5.6 7.6{b (0 4)} 7.6{b (0 4 0)} 5.6{v} x.6 | "
            + ":8 3.6{sib} 5.6{ss} 7.6{sod} 5.6{g} 5.6 5.6{sou} 4.6{sia} 7.6 |");

        var read = ThroughText(score);

        Assert.Equal(Notes(score), Notes(read));
    }

    [Fact]
    public void RoundTrip_NotesTiedFromTheNoteBefore_LastUntilTheNextNote()
    {
        var score = TestSongs.FromAlphaTex(Header + ":2 5.6 :4 7.6 -.6 | :1 -.6 | :2 3.6 3.6 |");

        var read = ThroughText(score);

        // The tied notes have no text: the 5 lasts to the 7, the 7 to the end of its bar (the empty bar after it is rests), and the same holds in the last bar.
        Assert.Equal(["0@0+1920: 1.5", "0@1920+1920: 1.7", "2@0+1920: 1.3", "2@1920+1920: 1.3"], Notes(read));
    }

    [Fact]
    public void RoundTrip_ThreeFourTime_AndATuningWithALetterThatRepeats()
    {
        var score = TestSongs.FromAlphaTex("\\title \"R\" . \\tuning D4 A3 F3 C3 G2 D2 \\ts 3 4 :4 0.6 3.5 5.4 | 0.1 0.2 0.3 |");

        var read = ThroughText(score);

        Assert.Equal(Notes(score), Notes(read));
        Assert.Equal(Tuning(score), Tuning(read));
        Assert.All(read.MasterBars, masterBar => Assert.Equal((3, 4), ((int)masterBar.TimeSignatureNumerator, (int)masterBar.TimeSignatureDenominator)));
    }

    [Fact]
    public void RoundTrip_ABassOfFourStringsAndASevenStringGuitar()
    {
        var bass = TestSongs.FromAlphaTex("\\title \"R\" . \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 |");
        var seven = TestSongs.FromAlphaTex("\\title \"R\" . \\tuning E4 B3 G3 D3 A2 E2 B1 :4 0.7 3.7 2.6 0.6 |");

        Assert.Equal(Notes(bass), Notes(ThroughText(bass)));
        Assert.Equal(Tuning(bass), Tuning(ThroughText(bass)));
        Assert.Equal(Notes(seven), Notes(ThroughText(seven)));
        Assert.Equal(Tuning(seven), Tuning(ThroughText(seven)));
    }

    [Fact]
    public void RoundTrip_ManyBars_GoThroughRowsOfEightyCharacters_AndComeBackAsOneTrack()
    {
        string bars = string.Concat(Enumerable.Range(0, 12).Select(bar => $":4 {bar}.6 {bar + 1}.5 {bar + 2}.4 {bar}.3 | "));
        var score = TestSongs.FromAlphaTex(Header + bars);

        var read = ThroughText(score);

        Assert.Single(read.Tracks);
        Assert.Equal(12, read.MasterBars.Count);
        Assert.Equal(Notes(score), Notes(read));
    }

    [Fact]
    public void RoundTrip_ADenseBar_KeepsEveryFretAndString_EvenWhenTheRhythmIsOnlyRough()
    {
        // Sixteenths with two-digit frets need more room than three columns for an eighth, so the bar grows; the notes and their order stay.
        var score = TestSongs.FromAlphaTex(Header + ":16 10.6 12.6 13.6 15.6 10.6 12.6 13.6 15.6 :4 0.6 0.6 | :4 0.6 0.6 0.6 0.6 |");

        var read = ThroughText(score);

        var frets = read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => !beat.IsRest).Select(beat => (int)beat.Notes[0].Fret);
        Assert.Equal([10, 12, 13, 15, 10, 12, 13, 15, 0, 0], frets);
    }

    /// <summary>The notes of every beat with notes, in order, without their times (the text holds the rhythm only roughly).</summary>
    private static List<string> NotesInOrder(Score score) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.Where(beat => !beat.IsRest)
            .Select(beat => string.Join(" ", beat.Notes.OrderBy(note => note.String).Select(Describe)))),
    ];

    [Theory]
    [InlineData(32, "", 32, "5.6 6.6 7.6 8.6")]
    [InlineData(32, "", 32, "5.6 6.5 7.6 8.5")]
    [InlineData(32, "{tu 3}", 48, "5.6 6.6 7.6 8.6")]
    [InlineData(32, "{tu 3}", 48, "5.6 6.5 7.6 8.5")]
    [InlineData(16, "{tu 7}", 28, "5.6 6.6 7.6 8.6")]
    [InlineData(16, "{tu 7}", 28, "5.6 6.5 7.6 8.5")]
    public void RoundTrip_ABarOfAFastRun_KeepsEveryFretInOrder(int value, string tuplet, int count, string pattern)
    {
        string[] notes = pattern.Split(' ');
        string run = string.Join(" ", Enumerable.Range(0, count).Select(index => notes[index % notes.Length] + tuplet));
        var score = TestSongs.FromAlphaTex($"{Header}:{value} {run} |");

        var read = ThroughText(score);

        Assert.Equal(count, NotesInOrder(score).Count);
        Assert.Equal(NotesInOrder(score), NotesInOrder(read));
    }
}
