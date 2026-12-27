using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A change to an instrument in another pitch inside a MusicXML part, also between two notes of a bar.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlTransposeChangeTests
{
    private const int AltoSax = -9;
    private const string Warning = "Part Reed 1 changes its instrument at bar 2; the page shows the whole part in the written pitch of most of its notes.";

    private static string Note(string step, int octave, string inside = "", string notations = "") =>
        $"<note>{inside}<pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>{notations}</note>";

    private static string Transpose(int semitones, int? fifths = null) => "<attributes>"
        + (fifths is { } key ? string.Create(CultureInfo.InvariantCulture, $"<key><fifths>{key}</fifths></key>") : "")
        + string.Create(CultureInfo.InvariantCulture, $"<transpose><chromatic>{semitones}</chromatic></transpose></attributes>");

    private static byte[] Song(params string[] bars)
    {
        var measures = new StringBuilder();
        for (int index = 0; index < bars.Length; index++)
        {
            string head = index == 0
                ? "<attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time></attributes>"
                : "";
            measures.Append(CultureInfo.InvariantCulture, $"<measure number=\"{index + 1}\">{head}{bars[index]}</measure>");
        }

        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + "<part-list><score-part id=\"P1\"><part-name>Reed 1</part-name></score-part></part-list>"
            + $"<part id=\"P1\">{measures}</part></score-partwise>");
    }

    private static string Four(string step, int octave) => string.Concat(Enumerable.Repeat(Note(step, octave), 4));

    private static List<int> Pitches(Score score) => TrackSongs.Notes(score.Tracks[0]).Select(note => (int)note.RealValue).ToList();

    private static List<string> WarningsOfARun(byte[] song)
    {
        var warnings = new List<string>();
        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);
        return warnings;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FluteToAltoSax_SoundsRightBehindTheChange_OnTheThirdBeatAndAtABarStart(bool isAtBarStart)
    {
        string flute = Note("C", 5) + Note("C", 5);
        string sax = Note("A", 4) + Note("A", 4);
        string second = isAtBarStart ? Transpose(AltoSax) + sax + sax : flute + Transpose(AltoSax) + sax;
        byte[] song = Song(Four("C", 5), second, Four("A", 4), Four("A", 4));

        var score = ScoreReader.Load(song);

        int fluteNotes = isAtBarStart ? 4 : 6;
        List<int> expected = [.. Enumerable.Repeat(72, fluteNotes), .. Enumerable.Repeat(60, 16 - fluteNotes)];
        Assert.Equal(expected, Pitches(score));
        Assert.Equal(AltoSax, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal(expected, Pitches(TestSongs.RoundTrip(score)));
        Assert.Contains(Warning, WarningsOfARun(song));
    }

    [Fact]
    public void TwoChangesAndBack_EachStretchSoundsInItsOwnPitch()
    {
        string bar = Note("C", 5) + Transpose(AltoSax) + Note("A", 4) + Transpose(-2) + Note("D", 5) + Transpose(0) + Note("C", 5);

        var score = ScoreReader.Load(Song(Four("C", 5), bar, Four("C", 5)));

        Assert.Equal([72, 72, 72, 72, 72, 60, 72, 72, 72, 72, 72, 72], Pitches(score));
        Assert.Equal(0, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }

    [Fact]
    public void OneTransposeAtBarOne_StaysAsItWas_WithoutAWord()
    {
        byte[] song = Song(Transpose(-2) + Four("D", 5), Four("D", 5));

        var score = ScoreReader.Load(song);

        Assert.All(Pitches(score), pitch => Assert.Equal(72, pitch));
        Assert.Equal(-2, score.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.DoesNotContain(WarningsOfARun(song), warning => warning.Contains("changes its instrument", StringComparison.Ordinal));
    }

    [Fact]
    public void TheKeysOfTheBarsBeforeAndBehindAChange_StayTheConcertKey()
    {
        string second = Note("C", 5) + Note("C", 5) + Transpose(AltoSax, fifths: 3) + Note("A", 4) + Note("A", 4);

        var score = ScoreReader.Load(Song(Four("C", 5), second, Four("A", 4), Four("A", 4)));

        Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
    }

    [Fact]
    public void TwoPartsOfOneId_StillOpen_AndAreRead()
    {
        const string part = "<score-part id=\"P1\"><part-name>Reed 1</part-name></score-part>";
        byte[] song = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Song(Four("C", 5)))
            .Replace("</part-list>", part + "</part-list>", StringComparison.Ordinal));

        // The reader may give the notes to either of the two tracks.
        Assert.NotEmpty(ScoreReader.Load(song).Tracks.SelectMany(TrackSongs.Notes));
        Assert.DoesNotContain(WarningsOfARun(song), warning => warning.Contains("changes its instrument", StringComparison.Ordinal));
    }

    [Fact]
    public void AChordAndATie_OverTheChange()
    {
        const string tieStart = "<notations><tied type=\"start\"/></notations>";
        const string tieStop = "<notations><tied type=\"stop\"/></notations>";
        string chord = Note("A", 4) + Note("E", 5, "<chord/>");
        string bar = chord + Note("C", 5) + Note("A", 4, notations: tieStart) + Transpose(AltoSax) + Note("A", 4, notations: tieStop);

        var score = ScoreReader.Load(Song(bar, chord + chord + chord + chord));

        var first = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.True(first[3].Notes[0].IsTieDestination);
        Assert.Equal(69, (int)first[3].Notes[0].RealValue);
        Assert.Equal([60, 67], score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes.Select(note => (int)note.RealValue).Order());
    }
}
