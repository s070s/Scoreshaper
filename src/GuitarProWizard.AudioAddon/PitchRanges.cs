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

/// <summary>The lowest note of each kind of instrument, and the pitches searched for it.</summary>
public static class PitchRanges
{
    /// <summary>The open low E string of a guitar in standard tuning (E2). Lower notes are low notes: a start is harder to see in them.</summary>
    public const int GuitarLowestMidi = 40;

    private const int BassLowestMidi = 23; // the open low B string of a five-string bass (B0)
    private const int VoiceLowestMidi = 36; // C2, the lowest bass voices
    private const int HighestSearchedMidi = 96; // C7

    /// <summary>The lowest note the kind normally plays, or null for kinds that are not searched for single notes.</summary>
    public static int? LowestNote(AudioKind kind) => kind switch
    {
        AudioKind.Guitar => GuitarLowestMidi,
        AudioKind.Bass => BassLowestMidi,
        AudioKind.Voice => VoiceLowestMidi,
        _ => null,
    };

    /// <summary>
    /// The pitches searched for single notes: E1 to C7, as the accuracy numbers were measured (a guitar may be tuned down), and lower
    /// only for an instrument that goes lower (the low B of a bass).
    /// </summary>
    public static PitchRange SearchRange(AudioKind kind) =>
        new(Math.Min(SpectrumNotes.LowestMidi, LowestNote(kind) ?? SpectrumNotes.LowestMidi), HighestSearchedMidi);
}
