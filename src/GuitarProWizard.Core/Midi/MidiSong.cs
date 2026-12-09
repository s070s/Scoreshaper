namespace GuitarProWizard.Core.Midi;

/// <summary>One note of a MIDI file, in MIDI ticks, with its note-on velocity (1-127).</summary>
public sealed record MidiNote(long StartTick, long EndTick, int Pitch, int Velocity = MidiNote.DefaultVelocity)
{
    /// <summary>General MIDI's usual velocity, for a note made without one.</summary>
    public const int DefaultVelocity = 64;
}

/// <summary>The notes of one MIDI track and channel; becomes one track of the song.</summary>
public sealed class MidiPart
{
    public string Name { get; init; } = "";

    /// <summary>General MIDI program (instrument sound), 0-127.</summary>
    public int Program { get; init; }

    public bool IsDrums { get; init; }

    public List<MidiNote> Notes { get; } = [];
}

public sealed record MidiTimeSignature(long Tick, int Numerator, int Denominator);

public sealed record MidiTempo(long Tick, double BeatsPerMinute);

/// <summary>Everything the converter needs from a MIDI file, independent of the MIDI library.</summary>
public sealed class MidiSong
{
    public string Title { get; init; } = "";

    public int TicksPerQuarter { get; init; }

    public List<MidiPart> Parts { get; } = [];

    /// <summary>Sorted by tick; the first one is at tick 0.</summary>
    public List<MidiTimeSignature> TimeSignatures { get; } = [];

    /// <summary>Sorted by tick; the first one is at tick 0.</summary>
    public List<MidiTempo> Tempos { get; } = [];
}
