using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// One channel message of a song, at its time in song milliseconds (the tempo changes already taken into account), with the
/// MIDI track it came from. Status holds the kind (high four bits) and the channel (low four bits), as on the wire.
/// </summary>
public readonly record struct SoundEvent(double Milliseconds, int Chunk, byte Status, byte Data1, byte Data2)
{
    public const int NoteOffKind = 0x80;
    public const int NoteOnKind = 0x90;
    public const int NotePressureKind = 0xA0;
    public const int ControllerKind = 0xB0;
    public const int ProgramKind = 0xC0;
    public const int ChannelPressureKind = 0xD0;
    public const int PitchBendKind = 0xE0;

    public int Kind => Status & 0xF0;

    public int Channel => Status & 0x0F;

    /// <summary>A note that starts sounding (a note-on with velocity 0 is a note-off, as the MIDI standard says).</summary>
    public bool IsNoteOn => Kind == NoteOnKind && Data2 > 0;

    public bool IsNoteOff => Kind == NoteOffKind || (Kind == NoteOnKind && Data2 == 0);

    /// <summary>The message as one number for Windows' midiOutShortMsg: status, then the two data bytes.</summary>
    public int Packed => Status | (Data1 << 8) | (Data2 << 16);

    public static SoundEvent Of(double milliseconds, int chunk, int kind, int channel, int data1, int data2) =>
        new(milliseconds, chunk, (byte)(kind | channel), (byte)data1, (byte)data2);
}

/// <summary>
/// A song's MIDI as a list of channel messages in play order, each at its time in milliseconds: what the playback engine
/// sends to the sound output. Messages at the same time go note-offs first, then settings (instrument, controllers, bend),
/// then note-ons, so a note struck again is not cut and a new instrument is set before its first note.
/// </summary>
public sealed class SoundTimeline
{
    private const double MicrosecondsPerMillisecond = 1000;
    private const int MaxDataValue = 0x7F;
    private const int DataBits = 7;

    private DrumMix? drums;

    private SoundTimeline(List<SoundEvent> events)
    {
        Events = events;
        LengthMilliseconds = events.Count == 0 ? 0 : events[^1].Milliseconds;
    }

    public IReadOnlyList<SoundEvent> Events { get; }

    /// <summary>The time of the last message (normally the end of the last note).</summary>
    public double LengthMilliseconds { get; }

    /// <summary>How the drum channel is sounded; worked out the first time it is asked for.</summary>
    public DrumMix Drums => drums ??= DrumMix.Of(Events);

    /// <summary>Reads Standard MIDI File bytes. Throws what the MIDI reader throws for bytes that are not a MIDI file.</summary>
    public static SoundTimeline From(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        return From(Dry.MidiFile.Read(stream));
    }

    /// <summary>The same from a MIDI file that is already read, so a caller that needs the file for more than the sound reads the bytes once.</summary>
    public static SoundTimeline From(Dry.MidiFile file)
    {
        var tempoMap = file.GetTempoMap();
        var events = new List<PlayOrderItem>();
        long sequence = 0;
        int chunk = 0;
        foreach (var trackChunk in file.GetTrackChunks())
        {
            foreach (var timed in trackChunk.GetTimedEvents())
            {
                if (MessageOf(timed.Event, chunk) is not { } message)
                {
                    continue;
                }

                double milliseconds = TimeConverter.ConvertTo<MetricTimeSpan>(timed.Time, tempoMap).TotalMicroseconds / MicrosecondsPerMillisecond;
                events.Add(new PlayOrderItem(message with { Milliseconds = milliseconds }, OrderOf(message), sequence++));
            }

            chunk++;
        }

        return new SoundTimeline(InPlayOrder(events));
    }

    /// <summary>
    /// This song with more messages (the metronome's clicks), all in play order. The song's messages are in play order already, so the few added ones
    /// are put in order and merged in one pass; a message at the same time and kind as a song message comes after it, as when all were sorted together.
    /// </summary>
    public SoundTimeline With(IEnumerable<SoundEvent> added)
    {
        long sequence = 0;
        var extra = added.Select(message => new PlayOrderItem(message, OrderOf(message), sequence++)).ToArray();
        return new SoundTimeline(Merged(Events, extra, addedFirstOnATie: false));
    }

    /// <summary>This song with some messages (given by their place in <see cref="Events"/>) at another time and some left out, in play order again.</summary>
    public SoundTimeline Changed(IReadOnlyDictionary<int, double> movedTo, IReadOnlySet<int> leftOut)
    {
        var stayed = new List<SoundEvent>(Events.Count);
        var moved = new List<PlayOrderItem>(movedTo.Count);
        for (int index = 0; index < Events.Count; index++)
        {
            if (leftOut.Contains(index))
            {
                continue;
            }

            if (movedTo.TryGetValue(index, out double milliseconds))
            {
                var message = Events[index] with { Milliseconds = milliseconds };
                moved.Add(new PlayOrderItem(message, OrderOf(message), index));
                continue;
            }

            stayed.Add(Events[index]);
        }

        // Only the moved ones are sorted: the others are in play order already. A note only moves later, so at a tie it was struck first (a keyswitch).
        return new SoundTimeline(Merged(stayed, [.. moved], addedFirstOnATie: true));
    }

    private static List<SoundEvent> Merged(IReadOnlyList<SoundEvent> inPlayOrder, PlayOrderItem[] extra, bool addedFirstOnATie)
    {
        Array.Sort(extra);
        var merged = new List<SoundEvent>(inPlayOrder.Count + extra.Length);
        int next = 0;
        foreach (var message in inPlayOrder)
        {
            while (next < extra.Length && IsBefore(extra[next], message, addedFirstOnATie))
            {
                merged.Add(extra[next++].Event);
            }

            merged.Add(message);
        }

        for (; next < extra.Length; next++)
        {
            merged.Add(extra[next].Event);
        }

        return merged;
    }

    private static bool IsBefore(PlayOrderItem added, SoundEvent songMessage, bool addedFirstOnATie)
    {
        int byTime = added.Event.Milliseconds.CompareTo(songMessage.Milliseconds);
        if (byTime != 0)
        {
            return byTime < 0;
        }

        int byKind = added.Order.CompareTo(OrderOf(songMessage));
        return byKind != 0 ? byKind < 0 : addedFirstOnATie;
    }

    /// <summary>A message with the three keys of the play order: time, then kind (note-offs, settings, note-ons), then the order it was read in.</summary>
    private readonly record struct PlayOrderItem(SoundEvent Event, int Order, long Sequence) : IComparable<PlayOrderItem>
    {
        public int CompareTo(PlayOrderItem other)
        {
            int byTime = Event.Milliseconds.CompareTo(other.Event.Milliseconds);
            if (byTime != 0)
            {
                return byTime;
            }

            int byKind = Order.CompareTo(other.Order);
            return byKind != 0 ? byKind : Sequence.CompareTo(other.Sequence);
        }
    }

    // An array sort on the keys: a song has about 190,000 messages and the LINQ three-key sort cost 42 ms of every edit's wait. The read order is
    // the last key and is never equal, so the order is the same as the stable LINQ sort gave, ties included.
    private static List<SoundEvent> InPlayOrder(List<PlayOrderItem> events)
    {
        var items = events.ToArray();
        Array.Sort(items);
        var sorted = new List<SoundEvent>(items.Length);
        foreach (var item in items)
        {
            sorted.Add(item.Event);
        }

        return sorted;
    }

    /// <summary>The index of the first message at or after the time (the count of messages when none is).</summary>
    public int IndexAt(double milliseconds)
    {
        int low = 0;
        int high = Events.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (Events[middle].Milliseconds < milliseconds)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static int OrderOf(SoundEvent message) => message.IsNoteOff ? 0 : message.IsNoteOn ? 2 : 1;

    private static SoundEvent? MessageOf(Dry.MidiEvent midiEvent, int chunk) => midiEvent switch
    {
        Dry.NoteOnEvent on => SoundEvent.Of(0, chunk, SoundEvent.NoteOnKind, on.Channel, on.NoteNumber, on.Velocity),
        Dry.NoteOffEvent off => SoundEvent.Of(0, chunk, SoundEvent.NoteOffKind, off.Channel, off.NoteNumber, off.Velocity),
        Dry.ControlChangeEvent control => SoundEvent.Of(0, chunk, SoundEvent.ControllerKind, control.Channel, control.ControlNumber, control.ControlValue),
        Dry.ProgramChangeEvent program => SoundEvent.Of(0, chunk, SoundEvent.ProgramKind, program.Channel, program.ProgramNumber, 0),
        Dry.PitchBendEvent bend => SoundEvent.Of(0, chunk, SoundEvent.PitchBendKind, bend.Channel, bend.PitchValue & MaxDataValue, bend.PitchValue >> DataBits),
        Dry.ChannelAftertouchEvent pressure => SoundEvent.Of(0, chunk, SoundEvent.ChannelPressureKind, pressure.Channel, pressure.AftertouchValue, 0),
        Dry.NoteAftertouchEvent pressure => SoundEvent.Of(0, chunk, SoundEvent.NotePressureKind, pressure.Channel, pressure.NoteNumber, pressure.AftertouchValue),
        _ => null,
    };
}
