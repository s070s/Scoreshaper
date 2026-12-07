using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>A pitch range as MIDI note numbers (60 is middle C) with the matching frequencies.</summary>
public sealed record PitchRange(int LowestMidi, int HighestMidi)
{
    private const double ConcertA4Hertz = 440;
    private const int ConcertA4Midi = 69;
    private const int SemitonesPerOctave = 12;

    public double LowestHertz => MidiToHertz(LowestMidi);

    public double HighestHertz => MidiToHertz(HighestMidi);

    public static double MidiToHertz(int midi) => ConcertA4Hertz * Math.Pow(2, (double)(midi - ConcertA4Midi) / SemitonesPerOctave);
}

/// <summary>The pitch range the pitch finder searches for each kind of instrument.</summary>
public static class PitchRanges
{
    // Guitar in standard tuning: low E string open (E2) up to the 24th fret of the high E string (E6).
    public static readonly PitchRange Guitar = new(LowestMidi: 40, HighestMidi: 88);

    // Bass: the open low B string of a five-string bass (B0) up to the 24th fret of the G string (G4).
    public static readonly PitchRange Bass = new(LowestMidi: 23, HighestMidi: 67);

    // Voice: from C2 (the lowest bass voices) to C6 (the highest soprano notes).
    public static readonly PitchRange Voice = new(LowestMidi: 36, HighestMidi: 84);

    /// <summary>The range for the kind, or null for drums, which have no pitch.</summary>
    public static PitchRange? For(AudioKind kind) => kind switch
    {
        AudioKind.Guitar => Guitar,
        AudioKind.Bass => Bass,
        AudioKind.Voice => Voice,
        _ => null,
    };
}
