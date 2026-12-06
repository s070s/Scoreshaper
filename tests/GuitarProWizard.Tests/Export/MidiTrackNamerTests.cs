using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Export;

public class MidiTrackNamerTests
{
    private static readonly byte[] Header = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 2, 0x03, 0xC0];

    // A tempo-only first track, then a note on channel 3.
    private static readonly byte[] TempoEvents = [0x00, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0x00, 0xFF, 0x2F, 0x00];
    private static readonly byte[] NoteEvents = [0x00, 0x92, 0x40, 0x64, 0x83, 0x60, 0x82, 0x40, 0x00, 0x00, 0xFF, 0x2F, 0x00];

    private static byte[] TwoTrackFile() =>
        [.. Header, .. "MTrk"u8, 0, 0, 0, (byte)TempoEvents.Length, .. TempoEvents, .. "MTrk"u8, 0, 0, 0, (byte)NoteEvents.Length, .. NoteEvents];

    private static List<string?> NamesOf(byte[] bytes) =>
        MidiFile.Read(new MemoryStream(bytes)).GetTrackChunks()
            .Select(chunk => chunk.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text)
            .ToList();

    [Fact]
    public void Name_GivesEachTrackTheNameOfItsChannel_AndKeepsTheNotes()
    {
        byte[] named = MidiTrackNamer.Name(TwoTrackFile(), new Dictionary<int, string> { [2] = " Lead Guitar " });

        Assert.Equal([null, "Lead Guitar"], NamesOf(named));
        var note = Assert.Single(MidiFile.Read(new MemoryStream(named)).GetNotes());
        Assert.Equal(0x40, (int)note.NoteNumber);
        Assert.Equal(480, note.Length);
    }

    [Fact]
    public void Name_LeavesAFileWithoutAKnownChannelOrNameAsItIs()
    {
        byte[] file = TwoTrackFile();

        Assert.Equal(file, MidiTrackNamer.Name(file, new Dictionary<int, string> { [5] = "Bass" }));
        Assert.Equal(file, MidiTrackNamer.Name(file, new Dictionary<int, string> { [2] = "  " }));
    }

    [Fact]
    public void Name_KeepsANameTheTrackAlreadyHas()
    {
        byte[] once = MidiTrackNamer.Name(TwoTrackFile(), new Dictionary<int, string> { [2] = "Lead Guitar" });

        Assert.Equal(once, MidiTrackNamer.Name(once, new Dictionary<int, string> { [2] = "Other" }));
    }

    [Fact]
    public void MidiWriter_PutsTheTempoInAFirstTrackOfItsOwn_AndNamesTheInstrumentTrack()
    {
        // A first track's name counts as the song title in music programs, so the instrument must not share it.
        var score = TestSongs.FromBarFrets(0, 2, 3, 5);
        score.Tracks[0].Name = "Rhythm Guitar";

        byte[] bytes = Core.Export.MidiWriter.ToBytes(score);

        Assert.Equal([null, "Rhythm Guitar"], NamesOf(bytes));
        var chunks = MidiFile.Read(new MemoryStream(bytes)).GetTrackChunks().ToList();
        Assert.Empty(chunks[0].GetNotes());
        Assert.Single(chunks[0].Events.OfType<SetTempoEvent>());
        Assert.Empty(chunks[1].Events.OfType<SetTempoEvent>());
        Assert.NotEmpty(chunks[1].GetNotes());
        Assert.Equal("", Core.Validation.OutputValidator.CheckMidi(bytes));
    }
}
