using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Core.Audio;

/// <summary>Writes the notes a job found as a one-track MIDI file in 4/4, with the tempos of the beats (the downbeats are found in a later stage).</summary>
public static class AudioMidiWriter
{
    private const int GuitarProgram = 27; // Electric Guitar (clean)
    private const int BassProgram = 33; // Electric Bass (finger)
    private const int PianoProgram = 0; // Acoustic Grand Piano
    private const int VoiceProgram = 54; // Synth Voice
    private const int DrumChannel = 9; // MIDI channel 10, counted from 0
    private const int NoteVelocity = 90;
    private const byte BeatsPerBar = 4;
    private const byte BeatUnit = 4;
    private const int MicrosecondsPerMinute = 60_000_000;

    // The notes of one tick are ordered: tempo first, then the notes that end, then the notes that start (a repeated
    // pitch must end before it starts again).
    private const int TempoOrder = 0;
    private const int NoteOffOrder = 1;
    private const int NoteOnOrder = 2;

    /// <summary>The track name of a kind of instrument, as the song shows it.</summary>
    public static string TrackName(AudioKind kind) => kind switch
    {
        AudioKind.Guitar => "Guitar (from audio)",
        AudioKind.Bass => "Bass (from audio)",
        AudioKind.Voice => "Voice (from audio)",
        AudioKind.Piano => "Piano (from audio)",
        AudioKind.Chords => "Chords (from audio)",
        _ => "Drums (from audio)",
    };

    public static byte[] ToBytes(AudioJobResult result, AudioKind kind, AudioTimeline timeline)
    {
        int channel = kind == AudioKind.Drums ? DrumChannel : 0;
        // The first track has no notes (it is the song's conductor: time signature and tempos); the instrument is the second.
        var conductorEvents = new List<(long Tick, int Order, MidiEvent Event)> { (0, TempoOrder, new TimeSignatureEvent(BeatsPerBar, BeatUnit)) };
        foreach (var tempo in timeline.Tempos())
        {
            long microseconds = (long)Math.Round(MicrosecondsPerMinute / tempo.BeatsPerMinute);
            conductorEvents.Add(((long)tempo.Beat * AudioTimeline.TicksPerQuarter, TempoOrder, new SetTempoEvent(microseconds)));
        }

        var noteEvents = new List<(long Tick, int Order, MidiEvent Event)> { (0, TempoOrder, new SequenceTrackNameEvent(TrackName(kind))) };
        if (kind != AudioKind.Drums)
        {
            noteEvents.Add((0, TempoOrder, new ProgramChangeEvent((SevenBitNumber)ProgramOf(kind)) { Channel = (FourBitNumber)channel }));
        }

        foreach (var note in result.Notes)
        {
            long start = timeline.ToTick(note.StartSeconds);
            long end = Math.Max(start + 1, timeline.ToTick(note.EndSeconds));
            var pitch = (SevenBitNumber)note.Pitch;
            noteEvents.Add((start, NoteOnOrder, new NoteOnEvent(pitch, (SevenBitNumber)NoteVelocity) { Channel = (FourBitNumber)channel }));
            noteEvents.Add((end, NoteOffOrder, new NoteOffEvent(pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }));
        }

        var file = new MidiFile(Chunk(conductorEvents), Chunk(noteEvents))
        {
            TimeDivision = new TicksPerQuarterNoteTimeDivision(AudioTimeline.TicksPerQuarter),
        };
        using var stream = new MemoryStream();
        file.Write(stream);
        return stream.ToArray();
    }

    /// <summary>MIDI stores the time since the previous event, so the events are put in order and their ticks turned into gaps.</summary>
    private static TrackChunk Chunk(List<(long Tick, int Order, MidiEvent Event)> events)
    {
        var chunk = new TrackChunk();
        long previousTick = 0;
        foreach (var (tick, _, midiEvent) in events.OrderBy(item => item.Tick).ThenBy(item => item.Order))
        {
            midiEvent.DeltaTime = tick - previousTick;
            previousTick = tick;
            chunk.Events.Add(midiEvent);
        }

        return chunk;
    }

    /// <summary>The General MIDI sound of a pitched kind (drums have none: they play on channel 10).</summary>
    public static int ProgramOf(AudioKind kind) => kind switch
    {
        AudioKind.Guitar => GuitarProgram,
        AudioKind.Bass => BassProgram,
        AudioKind.Chords => GuitarProgram,
        AudioKind.Piano => PianoProgram,
        _ => VoiceProgram,
    };
}
