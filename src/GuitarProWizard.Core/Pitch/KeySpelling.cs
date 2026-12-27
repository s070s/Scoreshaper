using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// How note names are spelled in a bar: with flats in a key with flats (Bb in F major), else with sharps (A# in E major and in C).
/// The octave is the one the note sounds in, C4 = middle C (MIDI 60), so the low E of a guitar is E2.
/// </summary>
public static class KeySpelling
{
    private const int OctaveOfMidiZero = -1;

    public static bool UsesFlats(Bar bar) => (int)bar.MasterBar.KeySignature < 0;

    /// <summary>How a key signature spells a moved chord name: flats or sharps, or null (like the old name) for a signature without either.</summary>
    public static bool? FlatsOfSignature(int signature) => signature == 0 ? null : signature < 0;

    /// <summary>The note name without its octave, spelled for the bar: "Bb" or "A#".</summary>
    public static string NameOf(int pitch, Bar bar) => KeyNames.PitchClassName(pitch, UsesFlats(bar));

    /// <summary>The octave number the pitch sounds in (60 = C4 → 4).</summary>
    public static int OctaveOf(int pitch) => (int)Math.Floor(pitch / (double)MusicLimits.SemitonesPerOctave) + OctaveOfMidiZero;

    /// <summary>The note name with its octave, spelled for the bar: "Bb4" or "A#4".</summary>
    public static string NameWithOctave(int pitch, Bar bar) => NameOf(pitch, bar) + OctaveOf(pitch).ToString(CultureInfo.InvariantCulture);

    /// <summary>The pitch of a note name's pitch class (0-11) in an octave: (0, 4) → 60.</summary>
    public static int PitchOf(int pitchClass, int octave) => ((octave - OctaveOfMidiZero) * MusicLimits.SemitonesPerOctave) + pitchClass;

    /// <summary>The names a pitch box offers, C to B, spelled for the bar.</summary>
    public static IReadOnlyList<string> Names(Bar bar) =>
        [.. Enumerable.Range(0, MusicLimits.SemitonesPerOctave).Select(pitchClass => KeyNames.PitchClassName(pitchClass, UsesFlats(bar)))];
}
