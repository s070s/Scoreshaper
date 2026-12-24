using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A MusicXML part with two instruments (flute and piccolo) names one on every note; its notes keep their pitches and are no drum hits.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlInstrumentTests
{
    private const int SnareKey = 38;
    private const int DrumChannel = 9;
    private static readonly int[] WindPitches = [72, 74, 76, 77];

    private static string Instrument(string id, string name, int channel, int program, int unpitched = 0) =>
        $"<score-instrument id=\"{id}\"><instrument-name>{name}</instrument-name></score-instrument>" +
        $"<midi-instrument id=\"{id}\"><midi-channel>{channel}</midi-channel><midi-program>{program}</midi-program>" +
        (unpitched > 0 ? $"<midi-unpitched>{unpitched}</midi-unpitched>" : "") + "</midi-instrument>";

    private static string Part(string id, string clef, string notes) =>
        $"<part id=\"{id}\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>" +
        $"<clef><sign>{clef}</sign><line>2</line></clef></attributes>{notes}</measure></part>";

    private static string Wind(string step, string instrument) =>
        $"<note><pitch><step>{step}</step><octave>5</octave></pitch><duration>1</duration><instrument id=\"{instrument}\"/><voice>1</voice><type>quarter</type></note>";

    private static string Hits(string instrument) => string.Concat(Enumerable.Repeat(
        $"<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>1</duration><instrument id=\"{instrument}\"/><voice>1</voice><type>quarter</type></note>", 4));

    private static byte[] Song()
    {
        // midi-unpitched counts from 1.
        string parts = "<score-part id=\"P1\"><part-name>Winds</part-name>" + Instrument("P1-I1", "Flute", 1, 74) + Instrument("P1-I2", "Piccolo", 2, 73) + "</score-part>" +
            "<score-part id=\"P2\"><part-name>Drums</part-name>" + Instrument("P2-I1", "Snare", 10, 1, SnareKey + 1) + "</score-part>" +
            "<score-part id=\"P3\"><part-name>Drums on a normal staff</part-name>" + Instrument("P3-I1", "Snare", 10, 1, SnareKey + 1) + "</score-part>";
        string winds = Wind("C", "P1-I1") + Wind("D", "P1-I2") + Wind("E", "P1-I1") + Wind("F", "P1-I2");
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list>{parts}</part-list>{Part("P1", "G", winds)}{Part("P2", "percussion", Hits("P2-I1"))}{Part("P3", "G", Hits("P3-I1"))}</score-partwise>");
    }

    private static List<Note> Notes(Track track) => TrackSongs.Notes(track).ToList();

    private static void AssertPitchesAndDrums(Score score)
    {
        Assert.All(Notes(score.Tracks[0]), note => Assert.False(note.IsPercussion));
        Assert.Equal(WindPitches, Notes(score.Tracks[0]).Select(note => (int)note.RealValue));
        foreach (var drums in score.Tracks.Skip(1))
        {
            Assert.All(Notes(drums), note => Assert.True(note.IsPercussion));
            Assert.Equal(Enumerable.Repeat(SnareKey, 4), Notes(drums).Select(DrumSounds.SoundingPitch));
        }
    }

    [Fact]
    public void FluteAndPiccolo_KeepTheirPitches_AndTheDrumPartsStayDrums()
    {
        var opened = ScoreReader.Load(Song());

        AssertPitchesAndDrums(opened);
        Assert.Empty(opened.Tracks[0].PercussionArticulations.ToList());
    }

    [Fact]
    public void FluteAndPiccolo_KeepTheirPitches_AfterAGuitarProSave() => AssertPitchesAndDrums(TestSongs.RoundTrip(ScoreReader.Load(Song())));

    [Fact]
    public void FluteAndPiccolo_KeepTheirPitches_InTheMidiSave()
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(ScoreReader.Load(Song()))));

        var notes = midi.GetNotes();

        Assert.Equal(WindPitches, notes.Where(note => (int)note.Channel != DrumChannel).OrderBy(note => note.Time).Select(note => (int)note.NoteNumber));
        Assert.All(notes.Where(note => (int)note.Channel == DrumChannel), note => Assert.Equal(SnareKey, (int)note.NoteNumber));
    }
}
