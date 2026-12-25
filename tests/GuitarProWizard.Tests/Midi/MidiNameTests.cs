using System.Text;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using static GuitarProWizard.Tests.Midi.MidiTestFiles;

namespace GuitarProWizard.Tests.Midi;

/// <summary>Names of tracks and titles of MIDI files. The code page of the PC is passed in where it matters, so no test depends on the PC.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MidiNameTests
{
    private const int Western = 1252;
    private const int Cyrillic = 1251;
    private const int Greek = 1253;

    /// <summary>The text whose Latin-1 bytes are these, for <see cref="MidiTestFiles.BytesOf"/>.</summary>
    private static string AsBytes(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private static string Utf8(string text) => AsBytes(Encoding.UTF8.GetBytes(text));

    private static TrackChunk NamedTrack(string name, int channel = 0) =>
        Chunk([(0, new SequenceTrackNameEvent(name)), .. NoteEvents(0, Quarter, 40, channel)]);

    /// <summary>The bytes of the first track name, each as one character.</summary>
    private static string NameBytes(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        var file = MidiFile.Read(stream, new ReadingSettings { TextEncoding = Encoding.Latin1 });
        return file.GetTrackChunks().SelectMany(chunk => chunk.Events.OfType<SequenceTrackNameEvent>()).First().Text;
    }

    private static byte[] NamedByTheApp(string name, int codePage) =>
        MidiTrackNamer.Name(BytesOf(Chunk(NoteEvents(0, Quarter, 40))), [name], codePage);

    private static List<string> ReadNames(byte[] midi, int codePage) => [.. MidiFileReader.Read(midi, [], codePage).Parts.Select(part => part.Name)];

    [Fact]
    public void Import_TakesControlCharactersOutOfTrackNamesAndTheTitle()
    {
        var conductor = Chunk((0, new SequenceTrackNameEvent("My\0 Song\r\n")));

        var score = MidiImporter.ToScore(BytesOf(conductor, NamedTrack("Guitar\0"), NamedTrack("Ba\nss", channel: 1)), []);

        Assert.Equal("My Song", score.Title);
        Assert.Equal(["Guitar", "Bass"], TrackSongs.Names(score));
    }

    [Theory]
    [InlineData(Western)]
    [InlineData(Cyrillic)]
    [InlineData(Greek)]
    public void AnAccentedName_ThatTheAppWrites_ReadsBackTheSame(int codePage)
    {
        byte[] midi = NamedByTheApp("Café", codePage);

        Assert.Equal(["Café"], ReadNames(midi, codePage));
    }

    [Fact]
    public void AnAccentedName_OnAWesternPc_HasTheSameBytesAsBefore() =>
        Assert.Equal("Café", NameBytes(NamedByTheApp("Café", Western)));

    [Fact]
    public void AGreekName_ThatTheAppWrites_IsUtf8AndReadsBack()
    {
        byte[] midi = NamedByTheApp("Κιθάρα", Western);

        Assert.Equal(Utf8("Κιθάρα"), NameBytes(midi));
        Assert.Equal(["Κιθάρα"], ReadNames(midi, Western));
    }

    [Fact]
    public void AGreekNameOfAnotherProgram_IsReadWithTheGreekCodePage()
    {
        byte[] greekBytes = CodePagesEncodingProvider.Instance.GetEncoding(Greek)!.GetBytes("Κιθάρα");

        Assert.Equal(["Κιθάρα"], ReadNames(BytesOf(NamedTrack(AsBytes(greekBytes))), Greek));
    }

    [Fact]
    public void Utf8GreekTitleAndTrackName_OpenWithEveryLetter()
    {
        var conductor = Chunk((0, new SequenceTrackNameEvent(Utf8("Το τραγούδι"))));

        var score = MidiImporter.ToScore(BytesOf(conductor, NamedTrack(Utf8("Κιθάρα"))), []);

        Assert.Equal("Το τραγούδι", score.Title);
        Assert.Equal(["Κιθάρα"], TrackSongs.Names(score));
    }

    [Fact]
    public void NamesOfASavedSong_OpenTheSame()
    {
        var original = TrackSongs.Build("\\track \"Café\" :4 0.6 r r r |", "\\track \"Κιθάρα\" :4 3.5 r r r |");

        var score = MidiImporter.ToScore(MidiWriter.ToBytes(original), []);

        Assert.Equal(["Café", "Κιθάρα"], TrackSongs.Names(score));
    }

    [Fact]
    public void ALongName_IsCutByWholeLetters()
    {
        string name = new string('a', 99) + "𝄞𝄞";

        byte[] midi = NamedByTheApp(name, Western);

        Assert.Equal([new string('a', 99) + "𝄞"], ReadNames(midi, Western));
    }

    [Theory]
    [InlineData("\"Caf?\"", "Café")]
    [InlineData("\"Caf??\"", "Café")]
    [InlineData("\"????????????\"", "Κιθάρα")]
    [InlineData("\"Why?\"", "Why?")]
    public void ASavedRule_WithQuestionMarks_StillFindsItsTrack(string rule, string trackName)
    {
        string[] names = ["Café", "Κιθάρα", "Μπάσο", "Why?", "Whys"];
        byte[] midi = BytesOf([.. names.Select((name, channel) => NamedTrack(Utf8(name), channel))]);

        var score = MidiImporter.ToScore(midi, []);

        var picked = TrackRule.Parse(rule).Select(score).Select(index => score.Tracks[index].Name);
        Assert.Equal([trackName], picked);
    }
}
