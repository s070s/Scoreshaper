using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>TuxGuitar 1.x writes the fret and string of a note before its length and its chord sign.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlNoteOrderTests
{
    private const string Chord = "<chord/>";

    private static string Pitch(string step) => $"<pitch><step>{step}</step><octave>3</octave></pitch>";

    private static string Marks(int stringNumber, int fret) =>
        $"<notations><technical><fret>{fret}</fret><string>{stringNumber}</string></technical></notations>";

    private static string Length(int duration, string type) => $"<voice>1</voice><duration>{duration}</duration><type>{type}</type>";

    /// <summary>The note as TuxGuitar 1.x writes it: the marks in front, the chord sign last.</summary>
    private static string Ruined(string step, int stringNumber, string chord, int duration = 2, string type = "half") =>
        $"<note>{Pitch(step)}{Marks(stringNumber, 3)}{Length(duration, type)}{chord}</note>";

    private static string Ordered(string step, int stringNumber, string chord, int duration = 2, string type = "half") =>
        $"<note>{chord}{Pitch(step)}{Length(duration, type)}{Marks(stringNumber, 3)}</note>";

    private static byte[] Song(string notes) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"3.0\"><part-list><score-part id=\"P1\"><part-name>Guitar</part-name>" +
        "</score-part></part-list><part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type>" +
        $"</time></attributes>{notes}</measure></part></score-partwise>");

    private static List<string> Beats(byte[] file) =>
        ScoreReader.Load(file).Tracks[0].Staves[0].Bars[0].Voices[0].Beats
            .Select(beat => $"{(int)beat.Duration}: {string.Join(" ", beat.Notes.Select(note => $"{(int)note.RealValue}/{note.String}/{note.Fret}").Order())}")
            .ToList();

    [Fact]
    public void ABarOfHalfNoteChords_WithTheMarksInFront_IsTheOrderedBar()
    {
        var ruined = Song(Ruined("C", 5, "") + Ruined("G", 4, Chord) + Ruined("D", 5, "") + Ruined("A", 4, Chord));
        var ordered = Song(Ordered("C", 5, "") + Ordered("G", 4, Chord) + Ordered("D", 5, "") + Ordered("A", 4, Chord));

        var beats = Beats(ruined);

        Assert.Equal(2, beats.Count);
        Assert.All(beats, beat => Assert.StartsWith("2: ", beat));
        Assert.Equal(Beats(ordered), beats);
    }

    [Fact]
    public void ANoteWithALyricBeforeItsDuration_KeepsItsLength()
    {
        string lyric = "<lyric><syllabic>single</syllabic><text>la</text></lyric>";
        var song = Song($"<note>{Pitch("C")}{lyric}{Length(2, "half")}</note><note>{Pitch("D")}{Length(2, "half")}</note>");

        var beats = Beats(song);

        Assert.Equal(2, beats.Count);
        Assert.All(beats, beat => Assert.StartsWith("2: ", beat));
    }

    [Fact]
    public void AFileInTheRightOrder_IsNotTouched()
    {
        string twoMarks = $"<note>{Pitch("C")}{Length(4, "whole")}{Marks(5, 3)}<made-up/>{Marks(5, 3)}<play/></note>";
        var file = Song(twoMarks);

        Assert.Same(file, MusicXmlNoteOrderFixer.Fix(file));
        var ordered = Song(Ordered("C", 5, "") + Ordered("G", 4, Chord));
        Assert.Same(ordered, MusicXmlNoteOrderFixer.Fix(ordered));
    }
}
