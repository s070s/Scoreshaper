using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Midi;

/// <summary>Small MIDI files with 480 ticks to the quarter note, made from events at their time.</summary>
internal static class MidiTestFiles
{
    public const int Quarter = 480;
    public const int Bar = Quarter * 4;

    public static byte[] BytesOf(params TrackChunk[] chunks)
    {
        var file = new MidiFile(chunks) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        // The library would split one track into one per channel unless the file is told to have one track.
        var format = chunks.Length == 1 ? MidiFileFormat.SingleTrack : MidiFileFormat.MultiTrack;
        // Latin-1 writes every character of a text as the byte with its number, so a test can choose the bytes.
        file.Write(stream, format, new WritingSettings { TextEncoding = System.Text.Encoding.Latin1 });
        return stream.ToArray();
    }

    /// <summary>MIDI stores the time since the previous event, so absolute ticks are turned into gaps. Events of one tick keep their order.</summary>
    public static TrackChunk Chunk(params IEnumerable<(long Tick, MidiEvent Event)> events)
    {
        var chunk = new TrackChunk();
        long previous = 0;
        foreach (var (tick, midiEvent) in events.OrderBy(item => item.Tick))
        {
            midiEvent.DeltaTime = tick - previous;
            chunk.Events.Add(midiEvent);
            previous = tick;
        }

        return chunk;
    }

    public static (long Tick, MidiEvent Event)[] NoteEvents(long start, long end, int pitch, int channel = 0) =>
    [
        (start, new NoteOnEvent((SevenBitNumber)pitch, (SevenBitNumber)100) { Channel = (FourBitNumber)channel }),
        (end, new NoteOffEvent((SevenBitNumber)pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }),
    ];

    public static (long Tick, MidiEvent Event) ProgramAt(long tick, int program, int channel = 0) =>
        (tick, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel });

    public static (long Tick, MidiEvent Event) Control(long tick, int controller, int value, int channel = 0) =>
        (tick, new ControlChangeEvent((SevenBitNumber)controller, (SevenBitNumber)value) { Channel = (FourBitNumber)channel });

    /// <summary><paramref name="fromCentre"/> goes from -8192 to 8191.</summary>
    public static (long Tick, MidiEvent Event) Wheel(long tick, int fromCentre, int channel = 0) =>
        (tick, new PitchBendEvent((ushort)(8192 + fromCentre)) { Channel = (FourBitNumber)channel });
}
