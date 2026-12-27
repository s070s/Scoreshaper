using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>One key of a chord about to be entered: its pitch and the velocity it was played with (1 to 127).</summary>
public readonly record struct PlayedKey(int Pitch, int Velocity);

/// <summary>
/// Step entry from a MIDI keyboard (FR-N05), without any window: it groups the keys pressed together into chords (BR-GH10). A chord is the keys whose note-on
/// times lie within <see cref="ChordWindowMilliseconds"/> of the first key, and it is finished when every key is up or when the window has closed, whichever
/// comes first. A finished chord is one <see cref="RollStepEntry.EnterChord(RollModel, RollKeyContext, long, IReadOnlyList{PlayedKey})"/> edit, so one undo step.
/// The sustain pedal is ignored (BR-GH34). The keys held right now are always tracked, also while entering is off, for the chord name of FR-N28.
/// The score's step entry uses it with <see cref="NoWindow"/>: there a beat is entered when every key is up, however far apart the keys went down.
/// On a drum track (<see cref="IsDrumTrack"/>) hits are joined by time alone, in both editors: nobody holds a drum pad.
/// </summary>
/// <param name="chordWindowMilliseconds">How far apart the note-on times of one chord may be; <see cref="NoWindow"/> for no limit.</param>
public sealed class RollMidiStepEntry(double chordWindowMilliseconds = RollMidiStepEntry.ChordWindowMilliseconds)
{
    /// <summary>
    /// How far apart the note-on times of one chord may be. Fingers never land on the same millisecond: a chord played with one hand spreads over about 20 to
    /// 30 ms, so 40 ms joins it, while two notes played one after the other (even fast, over 80 ms apart) stay separate.
    /// </summary>
    public const double ChordWindowMilliseconds = 40;

    /// <summary>A window that never closes: a chord ends only when every key is up.</summary>
    public const double NoWindow = double.PositiveInfinity;

    private readonly List<PlayedKey> chord = [];
    private double chordStartMilliseconds;

    /// <summary>The MIDI keys held down now.</summary>
    public RollHeldKeys Held { get; } = new();

    /// <summary>True while played keys are collected into chords; false: the keys are only tracked.</summary>
    public bool IsOn { get; set; }

    /// <summary>
    /// True on a drum track: a chord takes the hits within <see cref="ChordWindowMilliseconds"/> of the first, and letting the pads go does not finish
    /// it. The caller finishes it with <see cref="Flush"/> when the window has closed.
    /// </summary>
    public bool IsDrumTrack { get; set; }

    /// <summary>True while a chord is still collecting keys: the caller finishes it with <see cref="Flush"/> once the window has closed.</summary>
    public bool HasOpenChord => chord.Count > 0;

    /// <summary>
    /// One thing played. Returns the chord that this event finished, or null. A key pressed after the window of an open chord has closed finishes that chord
    /// (and starts the next); the last key let go finishes the open chord, except on a drum track.
    /// </summary>
    public IReadOnlyList<PlayedKey>? Accept(MidiInputEvent played)
    {
        switch (played.Kind)
        {
            case MidiInputKind.NoteOn:
                Held.Press(played.Key);
                return IsOn ? AddKey(played) : null;
            case MidiInputKind.NoteOff:
                Held.Release(played.Key);
                return Held.Count == 0 && !IsDrumTrack ? Finish() : null;
            default:
                // The sustain pedal is no key (BR-GH34).
                return null;
        }
    }

    /// <summary>The open chord now (its window has closed, or a rest key was pressed), or null when there is none.</summary>
    public IReadOnlyList<PlayedKey>? Flush() => Finish();

    /// <summary>Forgets the held keys and the open chord (the roll lost its input, or another track or song is shown).</summary>
    public void Reset()
    {
        Held.Clear();
        chord.Clear();
    }

    private List<PlayedKey>? AddKey(MidiInputEvent played)
    {
        List<PlayedKey>? finished = null;
        double window = IsDrumTrack ? ChordWindowMilliseconds : chordWindowMilliseconds;
        if (HasOpenChord && played.Milliseconds - chordStartMilliseconds >= window)
        {
            finished = Finish();
        }

        if (!HasOpenChord)
        {
            chordStartMilliseconds = played.Milliseconds;
        }

        // A number struck twice in one chord (two hi-hat numbers that are one drum) is one key, with the louder velocity.
        int same = chord.FindIndex(key => key.Pitch == played.Key);
        if (same >= 0)
        {
            chord[same] = new PlayedKey(played.Key, Math.Max(chord[same].Velocity, played.Velocity));
            return finished;
        }

        chord.Add(new PlayedKey(played.Key, played.Velocity));
        return finished;
    }

    private List<PlayedKey>? Finish()
    {
        if (!HasOpenChord)
        {
            return null;
        }

        var finished = chord.OrderBy(key => key.Pitch).ToList();
        chord.Clear();
        return finished;
    }
}
