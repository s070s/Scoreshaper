using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The drum numbers of the bells of the two ride cymbals.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RideBellTests
{
    private const int RideElement = 15;
    private const int BellVariation = 2;

    private static XElement Property(string name, int value) => new("Property", new XAttribute("name", name), new XElement(name, value));

    /// <summary>A .gpx file of one bar of drum hits that names each drum by element and variation, as Guitar Pro 6 does.</summary>
    private static byte[] GpxSong(bool isCompressed)
    {
        byte[] zip = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\track \"Drums\" \\instrument percussion :4 51 51 51 51"));
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        using var entry = archive.GetEntry("Content/score.gpif")!.Open();
        var document = XDocument.Load(entry);
        foreach (var note in document.Root!.Element("Notes")!.Elements("Note"))
        {
            note.Element("InstrumentArticulation")?.Remove();
            note.Element("Properties")!.Add(Property("Element", RideElement), Property("Variation", BellVariation));
        }

        foreach (var track in document.Root.Element("Tracks")!.Elements("Track"))
        {
            // Guitar Pro 6 has no drum list in its file.
            track.Element("InstrumentSet")?.Remove();
            track.Add(new XElement("GeneralMidi", new XAttribute("table", "Percussion")));
        }

        byte[] container = RseMixTests.ContainerOf(Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting)));
        return isCompressed ? RseMixTests.Compressed(container) : container;
    }

    private static List<int> DrumNumbers(Score score)
    {
        var track = score.Tracks[0];
        var notes = track.Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes);
        return [.. notes.Select(note => (int)track.PercussionArticulations[(int)note.PercussionArticulation].Id)];
    }

    private static List<int> MidiKeys(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => (int)note.NoteNumber)];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRideBellOfAGpxSong_IsTheRideBell_AlsoInMidiAndAfterASave(bool isCompressed)
    {
        var score = ScoreReader.Load(GpxSong(isCompressed));

        Assert.Equal([53, 53, 53, 53], DrumNumbers(score));
        Assert.Equal([53, 53, 53, 53], MidiKeys(score));
        Assert.Equal([53, 53, 53, 53], DrumNumbers(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData(59)]
    [InlineData(127)]
    public void ADrumOfAnOldSong_IsNotChanged(byte number)
    {
        var song = new OldSongBuilder { Tracks = [new TestTrack("Drums", Flags: 0x01) { Channel = 10 }] };

        var score = ScoreReader.Load(song.Build([[new TestBeat { Notes = [new TestNote(1, number)] }]]));

        Assert.Equal([number], DrumNumbers(score));
    }
}
