using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Midi;

/// <summary>One note of a MIDI file, in MIDI ticks, with its note-on velocity (1-127).</summary>
public sealed record MidiNote(long StartTick, long EndTick, int Pitch, int Velocity = MidiNote.DefaultVelocity)
{
    /// <summary>General MIDI's usual velocity, for a note made without one.</summary>
    public const int DefaultVelocity = 64;

    /// <summary>The pitch wheel while the note sounds, in song ticks from its start and in the app's scale; empty = in the centre.</summary>
    public IReadOnlyList<PitchWheelPoint> Wheel { get; init; } = [];
}

/// <summary>A change to another General MIDI program.</summary>
public sealed record MidiProgramChange(long Tick, int Program);

/// <summary>A key signature: sharps (positive) or flats (negative).</summary>
public sealed record MidiKey(long Tick, int Sharps, bool IsMinor);

/// <summary>A marker or a text of the file, without control characters.</summary>
public sealed record MidiText(long Tick, string Text);

/// <summary>The notes of one MIDI track and channel; becomes one track of the song.</summary>
public sealed class MidiPart
{
    public string Name { get; init; } = "";

    /// <summary>General MIDI program (instrument sound), 0-127.</summary>
    public int Program { get; init; }

    public bool IsDrums { get; init; }

    /// <summary>Neither the file nor the track name says which instrument plays: the part is a piano for want of anything better.</summary>
    public bool HasUnknownInstrument { get; init; }

    /// <summary>Controller 7 of the part's channel, 0-127; null when the file sets none.</summary>
    public int? Volume { get; init; }

    /// <summary>Controller 10 (pan) of the part's channel, 0-127; null when the file sets none.</summary>
    public int? Balance { get; init; }

    public List<MidiNote> Notes { get; } = [];

    /// <summary>The changes after the first note, sorted by tick.</summary>
    public List<MidiProgramChange> ProgramChanges { get; } = [];
}

public sealed record MidiTimeSignature(long Tick, int Numerator, int Denominator);

public sealed record MidiTempo(long Tick, double BeatsPerMinute);

/// <summary>Everything the converter needs from a MIDI file, independent of the MIDI library.</summary>
public sealed class MidiSong
{
    public string Title { get; init; } = "";

    /// <summary>The singer of a karaoke file; "" for every other file.</summary>
    public string Artist { get; init; } = "";

    /// <summary>Notes that start in the file and never end, held to the end of their track.</summary>
    public int NotesHeldToTheEnd { get; set; }

    public int TicksPerQuarter { get; init; }

    /// <summary>Where the latest track of the file ends; 0 when the file was read without its end marks.</summary>
    public long EndTick { get; init; }

    /// <summary>The shortest end mark of the tracks that have notes (<see cref="PartEnd"/>); 0 as <see cref="EndTick"/>.</summary>
    public long NoteTracksEndTick { get; init; }

    public List<MidiPart> Parts { get; } = [];

    /// <summary>Sorted by tick; the first one is at tick 0.</summary>
    public List<MidiTimeSignature> TimeSignatures { get; } = [];

    /// <summary>Sorted by tick; the first one is at tick 0.</summary>
    public List<MidiTempo> Tempos { get; } = [];

    /// <summary>Sorted by tick; empty when the file names no key.</summary>
    public List<MidiKey> Keys { get; } = [];

    /// <summary>The section markers, sorted by tick; none is empty.</summary>
    public List<MidiText> Markers { get; } = [];

    /// <summary>The plain texts of every track (no names, lyrics or markers), sorted by tick; none is empty.</summary>
    public List<MidiText> Texts { get; } = [];
}
