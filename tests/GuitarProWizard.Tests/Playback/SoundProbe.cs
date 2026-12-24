using System.Text.Json;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Interaction;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>One message the app sent to its sound output, with the time (milliseconds on the probe's clock) it went out.</summary>
internal readonly record struct ProbeMessage(double Milliseconds, int Status, int Data1, int Data2)
{
    public int Kind => Status & 0xF0;

    public int Channel => Status & 0x0F;

    public bool IsNoteOn => Kind == 0x90 && Data2 > 0;

    public bool IsNoteOff => Kind == 0x80 || (Kind == 0x90 && Data2 == 0);

    public bool IsController(int number) => Kind == 0xB0 && Data1 == number;

    /// <summary>The 14-bit pitch wheel value of a pitch-bend message (8192 is the centre).</summary>
    public int PitchBendValue => Data1 | (Data2 << 7);
}

/// <summary>A note as the probe read it: key, velocity, when it started and how long it sounded (null while it is still sounding).</summary>
internal readonly record struct ProbeNote(int Channel, int Key, int Velocity, double StartMilliseconds, double? LengthMilliseconds);

/// <summary>A note as written in a MIDI file, in ticks.</summary>
internal readonly record struct FileNote(int Channel, int Key, int Velocity, long StartTicks, long LengthTicks, int TicksPerQuarter);

/// <summary>
/// The sound proof tool (SS-REL-260-SOUND-PROBE): it is the fake sound output and the clock of a <see cref="PlaybackEngine"/> (or a <see cref="LiveKeyPlayer"/>),
/// keeps every message the app sends with its time, and reads the notes (key, velocity, length) from them. This PC has no MIDI loopback driver, so the
/// app's own output seam is the capture point: the proof is the exact messages the engine sends to Windows' synth. A played MIDI file of them
/// (one tick = one millisecond) goes to the FluidSynth render in the media pipeline (measure-played-midi.ps1) for the levels.
/// </summary>
internal sealed class SoundProbe : ISoundOutput, IPlaybackClock
{
    private const int TicksPerQuarterOfPlayedMidi = 500;
    private const int NoteOnStatus = 0x90;
    private const int NoteOffStatus = 0x80;
    private const int ControllerStatus = 0xB0;
    private const int ProgramStatus = 0xC0;
    private const int PitchBendStatus = 0xE0;

    private readonly List<ProbeMessage> messages = [];

    /// <summary>The clock the engine reads; <see cref="Advance"/> moves it in whole milliseconds.</summary>
    public double Milliseconds { get; set; }

    public IReadOnlyList<ProbeMessage> Messages => messages;

    /// <summary>False while the output is said to be closed (a device switched off): the engine then waits, and gives up after <see cref="PlaybackEngine.OutputLostMilliseconds"/>.</summary>
    public bool IsOpen { get; set; } = true;

    /// <summary>False while the output cannot be opened again.</summary>
    public bool IsAvailable { get; set; } = true;

    /// <summary>How often the device was opened; the probe's user raises it to say the device was opened again.</summary>
    public int Opened { get; set; }

    public void Send(int message) =>
        messages.Add(new ProbeMessage(Milliseconds, message & 0xFF, (message >> 8) & 0x7F, (message >> 16) & 0x7F));

    public void Clear() => messages.Clear();

    /// <summary>Moves the clock on millisecond by millisecond, pumping the engine at each step (the app's sound thread pumps about as often).</summary>
    public void Advance(double milliseconds, PlaybackEngine? engine = null)
    {
        double until = Milliseconds + milliseconds;
        while (Milliseconds < until)
        {
            Milliseconds += 1;
            engine?.Pump();
        }
    }

    /// <summary>Plays the song from the given place to its end and its tail.</summary>
    public void PlayToEnd(PlaybackEngine engine, SoundTimeline song, double from = 0)
    {
        engine.Play(song, from);
        Advance(song.LengthMilliseconds + PlaybackEngine.TailMilliseconds + 100, engine);
    }

    /// <summary>The notes that went out, in the order they started; a note-off ends the oldest note that sounds on the same channel and key.</summary>
    public IReadOnlyList<ProbeNote> Notes()
    {
        var notes = new List<ProbeNote>();
        var sounding = new Dictionary<(int Channel, int Key), Queue<int>>();
        foreach (var message in messages)
        {
            var place = (message.Channel, message.Data1);
            if (message.IsNoteOn)
            {
                notes.Add(new ProbeNote(message.Channel, message.Data1, message.Data2, message.Milliseconds, null));
                if (!sounding.TryGetValue(place, out var open))
                {
                    open = sounding[place] = new Queue<int>();
                }

                open.Enqueue(notes.Count - 1);
            }
            else if (message.IsNoteOff && sounding.TryGetValue(place, out var open) && open.Count > 0)
            {
                int index = open.Dequeue();
                notes[index] = notes[index] with { LengthMilliseconds = message.Milliseconds - notes[index].StartMilliseconds };
            }
        }

        return notes;
    }

    /// <summary>The notes as the synth ends them: a note-off ends every note that sounds on its channel and key, not only the oldest.</summary>
    public IReadOnlyList<ProbeNote> NotesAsTheSynthHearsThem()
    {
        var notes = new List<ProbeNote>();
        foreach (var message in messages)
        {
            if (message.IsNoteOn)
            {
                notes.Add(new ProbeNote(message.Channel, message.Data1, message.Data2, message.Milliseconds, null));
                continue;
            }

            for (int index = 0; message.IsNoteOff && index < notes.Count; index++)
            {
                if (notes[index].LengthMilliseconds is null && notes[index].Channel == message.Channel && notes[index].Key == message.Data1)
                {
                    notes[index] = notes[index] with { LengthMilliseconds = message.Milliseconds - notes[index].StartMilliseconds };
                }
            }
        }

        return notes;
    }

    /// <summary>The most notes that sounded together at any moment (a note-on counts from its message, a note-off ends it).</summary>
    public int MostNotesAtOnce(Func<ProbeMessage, bool>? isCounted = null)
    {
        int now = 0;
        int most = 0;
        foreach (var message in messages.Where(message => isCounted?.Invoke(message) ?? true))
        {
            now += message.IsNoteOn ? 1 : message.IsNoteOff ? -1 : 0;
            most = Math.Max(most, now);
        }

        return most;
    }

    /// <summary>The notes that were struck and never ended (what would hang in the synth).</summary>
    public int HangingNotes() => Notes().Count(note => note.LengthMilliseconds is null);

    /// <summary>The played MIDI: every message at its time, one tick per millisecond (500 ticks a quarter at the default 120), ending at <paramref name="endMilliseconds"/> when given.</summary>
    public byte[] ToMidiBytes(double? endMilliseconds = null)
    {
        var chunk = new Dry.TrackChunk();
        double last = 0;
        foreach (var message in messages)
        {
            var midiEvent = ToMidiEvent(message);
            if (midiEvent is null)
            {
                continue;
            }

            midiEvent.DeltaTime = (long)Math.Round(message.Milliseconds - last);
            last = message.Milliseconds;
            chunk.Events.Add(midiEvent);
        }

        chunk.Events.Add(new Dry.MarkerEvent("end of played MIDI") { DeltaTime = endMilliseconds is { } end ? Math.Max(0, (long)Math.Round(end - last)) : 0 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarterOfPlayedMidi) }.Write(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Writes the played MIDI and, beside it, the notes the app sent (key, velocity, start, length in milliseconds) as JSON: the render script compares the WAV with that
    /// list. The folder is in the temp folder, never in the repository. Returns the path of the MIDI file.
    /// </summary>
    public string WritePlayedMidi(string name, double? endMilliseconds = null)
    {
        string folder = Path.Combine(Path.GetTempPath(), "claude", "ss-sound-probe");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".mid");
        File.WriteAllBytes(path, ToMidiBytes(endMilliseconds));
        var written = Notes().Select(note => new { note.Channel, note.Key, note.Velocity, note.StartMilliseconds, note.LengthMilliseconds });
        File.WriteAllText(Path.Combine(folder, name + ".notes.json"), JsonSerializer.Serialize(written));
        return path;
    }

    /// <summary>The notes of a MIDI file in ticks (how a saved MIDI says its tied notes are long).</summary>
    public static IReadOnlyList<FileNote> NotesOfFile(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        var file = Dry.MidiFile.Read(stream);
        int ticksPerQuarter = ((Dry.TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote;
        return [.. file.GetNotes().OrderBy(note => note.Time).Select(note => new FileNote(note.Channel, note.NoteNumber, note.Velocity, note.Time, note.Length, ticksPerQuarter))];
    }

    /// <summary>
    /// A MIDI file replayed as the input of a keyboard: each note-on, note-off and sustain message goes to the player at its time (the clock moves on by the file's
    /// own time), so no real keyboard take is needed. Messages the app does not use as input (program, pitch wheel) are left out.
    /// </summary>
    public void ReplayAsKeyboard(byte[] midi, LiveKeyPlayer keys, LiveVoice voice)
    {
        using var stream = new MemoryStream(midi);
        var file = Dry.MidiFile.Read(stream);
        var tempoMap = file.GetTempoMap();
        double origin = Milliseconds;
        foreach (var timed in file.GetTimedEvents().OrderBy(timed => timed.Time))
        {
            if (ToPacked(timed.Event) is not { } packed)
            {
                continue;
            }

            double due = origin + ((TimeSpan)timed.TimeAs<MetricTimeSpan>(tempoMap)).TotalMilliseconds;
            Advance(due - Milliseconds);
            if (MidiInputMessage.Decode(packed, "Replay", Milliseconds) is { } played)
            {
                keys.Play(played, voice);
            }
        }
    }

    private static int? ToPacked(Dry.MidiEvent midiEvent) => midiEvent switch
    {
        Dry.NoteOnEvent on => NoteOnStatus | on.Channel | (on.NoteNumber << 8) | (on.Velocity << 16),
        Dry.NoteOffEvent off => NoteOffStatus | off.Channel | (off.NoteNumber << 8),
        Dry.ControlChangeEvent change => ControllerStatus | change.Channel | (change.ControlNumber << 8) | (change.ControlValue << 16),
        _ => null,
    };

    private static Dry.MidiEvent? ToMidiEvent(ProbeMessage message)
    {
        var channel = (FourBitNumber)message.Channel;
        return message.Kind switch
        {
            NoteOnStatus => new Dry.NoteOnEvent((SevenBitNumber)message.Data1, (SevenBitNumber)message.Data2) { Channel = channel },
            NoteOffStatus => new Dry.NoteOffEvent((SevenBitNumber)message.Data1, (SevenBitNumber)message.Data2) { Channel = channel },
            ControllerStatus => new Dry.ControlChangeEvent((SevenBitNumber)message.Data1, (SevenBitNumber)message.Data2) { Channel = channel },
            ProgramStatus => new Dry.ProgramChangeEvent((SevenBitNumber)message.Data1) { Channel = channel },
            PitchBendStatus => new Dry.PitchBendEvent((ushort)message.PitchBendValue) { Channel = channel },
            _ => null,
        };
    }
}
