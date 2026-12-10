using GuitarProWizard.Core.Export;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Export;

public class MidiTrackEndFixerTests
{
    [Fact]
    public void Fix_MovesTheEndMarkerAfterLateNoteOffs()
    {
        // A note starts at 0, the track "ends" at 480, and the note-off follows 480 ticks later (like alphaTab writes it).
        byte[] header = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 1, 0x03, 0xC0];
        byte[] events = [0x00, 0x90, 0x40, 0x64, 0x83, 0x60, 0xFF, 0x2F, 0x00, 0x83, 0x60, 0x80, 0x40, 0x00];
        byte[] track = [.. "MTrk"u8, 0, 0, 0, (byte)events.Length, .. events];
        byte[] broken = [.. header, .. track];
        Assert.ThrowsAny<Exception>(() => MidiFile.Read(new MemoryStream(broken)));

        byte[] fixedBytes = MidiTrackEndFixer.Fix(broken);

        var note = Assert.Single(MidiFile.Read(new MemoryStream(fixedBytes)).GetNotes());
        Assert.Equal(960, note.Length);
    }

    [Fact]
    public void Fix_LeavesAProperFileAsItIs()
    {
        byte[] header = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 1, 0x03, 0xC0];
        byte[] events = [0x00, 0x90, 0x40, 0x64, 0x87, 0x40, 0x80, 0x40, 0x00, 0x00, 0xFF, 0x2F, 0x00];
        byte[] proper = [.. header, .. "MTrk"u8, 0, 0, 0, (byte)events.Length, .. events];

        Assert.Equal(proper, MidiTrackEndFixer.Fix(proper));
    }

    [Fact]
    public void Fix_EndsATrackThatHasNoEndMarker()
    {
        // A tempo track (tempo, then a time signature 1920 ticks later) with no end marker: Windows' MIDI player refuses the file.
        byte[] header = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 1, 0x03, 0xC0];
        byte[] events = [0x00, 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20, 0x8F, 0x00, 0xFF, 0x58, 0x04, 0x03, 0x02, 0x18, 0x08];
        byte[] unended = [.. header, .. "MTrk"u8, 0, 0, 0, (byte)events.Length, .. events];
        var strict = new ReadingSettings { MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Abort };
        Assert.ThrowsAny<Exception>(() => MidiFile.Read(new MemoryStream(unended), strict));

        byte[] fixedBytes = MidiTrackEndFixer.Fix(unended);

        byte[] ended = [.. events, 0x00, 0xFF, 0x2F, 0x00];
        Assert.Equal([.. header, .. "MTrk"u8, 0, 0, 0, (byte)ended.Length, .. ended], fixedBytes);
        Assert.Equal(2, MidiFile.Read(new MemoryStream(fixedBytes), strict).GetTrackChunks().Single().Events.Count);
    }

    [Fact]
    public void Fix_EndsAnEmptyTrackAndATrackThatStopsAfterATime()
    {
        byte[] header = [.. "MThd"u8, 0, 0, 0, 6, 0, 1, 0, 2, 0x03, 0xC0];
        byte[] dangling = [0x00, 0x90, 0x40, 0x64, 0x87, 0x40];
        byte[] input = [.. header, .. "MTrk"u8, 0, 0, 0, 0, .. "MTrk"u8, 0, 0, 0, (byte)dangling.Length, .. dangling];

        byte[] fixedBytes = MidiTrackEndFixer.Fix(input);

        byte[] endedDangling = [0x00, 0x90, 0x40, 0x64, 0x87, 0x40, 0xFF, 0x2F, 0x00];
        Assert.Equal([.. header, .. "MTrk"u8, 0, 0, 0, 4, 0x00, 0xFF, 0x2F, 0x00, .. "MTrk"u8, 0, 0, 0, (byte)endedDangling.Length, .. endedDangling], fixedBytes);
    }
}
