using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Arpeggio signs of a MusicXML song and of chords without strings: the notes start one after the other, the way the sign says.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlArpeggioTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";

    private static string Note(string step, int length, string type, bool isChord = false, string tie = "", string sign = "") =>
        $"<note>{(isChord ? "<chord/>" : "")}<pitch><step>{step}</step><octave>4</octave></pitch><duration>{length}</duration>{(tie.Length > 0 ? $"<tie type=\"{tie}\"/>" : "")}" +
        $"<voice>1</voice><type>{type}</type><notations>{(tie.Length > 0 ? $"<tied type=\"{tie}\"/>" : "")}{sign}</notations></note>";

    private static string Chord(string sign, string tie = "") =>
        Note("C", 2, "half", tie: tie, sign: sign) + Note("E", 2, "half", isChord: true, sign: sign) + Note("G", 2, "half", isChord: true, sign: sign);

    private static Score Opened(int program, string notes) => ScoreReader.Load(Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Part</part-name>" +
        "<score-instrument id=\"I1\"><instrument-name>I</instrument-name></score-instrument>" +
        $"<midi-instrument id=\"I1\"><midi-program>{program}</midi-program></midi-instrument></score-part></part-list>" +
        $"<part id=\"P1\"><measure number=\"1\">{Attributes}{notes}</measure></part></score-partwise>"));

    /// <summary>Every note start of the MIDI, as "tick:key", in time order.</summary>
    private static List<string> Starts(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).ThenBy(note => (int)note.NoteNumber)
            .Select(note => $"{note.Time}:{(int)note.NoteNumber}")];

    [Theory]
    [InlineData(1, "<arpeggiate/>", BrushType.ArpeggioDown, "0:60 60:64 120:67")]
    [InlineData(1, "<arpeggiate direction=\"up\"/>", BrushType.ArpeggioDown, "0:60 60:64 120:67")]
    [InlineData(1, "<arpeggiate direction=\"down\"/>", BrushType.ArpeggioUp, "0:67 60:64 120:60")]
    [InlineData(26, "<arpeggiate/>", BrushType.ArpeggioDown, "0:60 60:64 120:67")]
    [InlineData(26, "<arpeggiate direction=\"up\"/>", BrushType.ArpeggioDown, "0:60 60:64 120:67")]
    [InlineData(26, "<arpeggiate direction=\"down\"/>", BrushType.ArpeggioUp, "0:67 60:64 120:60")]
    public void AnArpeggio_PlaysNoteAfterNoteTheWayOfItsSign(int program, string sign, BrushType stroke, string starts)
    {
        var score = Opened(program, Chord(sign) + Note("C", 2, "half"));

        Assert.Equal(stroke, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].BrushType);
        Assert.Equal(starts.Split(' ').Append("1920:60"), Starts(score));
    }

    [Fact]
    public void APianoChordOfAGuitarProSong_IsSpread()
    {
        var opened = TestSongs.RoundTrip(Opened(1, Chord("<arpeggiate direction=\"down\"/>") + Note("C", 2, "half")));

        Assert.Equal(["0:67", "60:64", "120:60", "1920:60"], Starts(opened));
    }

    [Fact]
    public void ATiedNote_IsLeftAlone()
    {
        var score = Opened(1, Note("C", 2, "half", tie: "start") + Chord("<arpeggiate/>", tie: "stop"));

        Assert.Equal(["0:60", "1920:64", "2040:67"], Starts(score));
    }

    [Fact]
    public void AStrumOnStrings_IsNotSpreadTwice()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :1 (0.1 0.2 0.3){ad 120} |");
        var file = new AlphaTab.Midi.MidiFile();
        new AlphaTab.Midi.MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), new AlphaTab.Midi.AlphaSynthMidiFileHandler(file, true)).Generate();
        var theirs = MidiFile.Read(new MemoryStream(AlphaTabBytes.ToArray(file.ToBinary()))).GetNotes().Select(note => $"{note.Time}:{(int)note.NoteNumber}");

        Assert.Equal(theirs.Order(StringComparer.Ordinal), Starts(score).Order(StringComparer.Ordinal));
    }
}
