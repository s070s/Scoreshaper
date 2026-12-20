// Follows drop_quiet_overtones in the research's research/audio/transcribe.py.
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Basic Pitch often adds the octave, twelfth and double octave of a guitar note as notes of their own. This leaves out a quiet
/// note that is 12, 19 or 24 semitones above a louder note that starts with it. It is for single notes only: in a chord the
/// octaves are real notes, so for chords (and piano) it stays off.
/// </summary>
public static class OvertoneFilter
{
    /// <summary>The note and the louder one below it start within this many seconds of each other (the same 50 ms as the scoring).</summary>
    public const double StartToleranceSeconds = 0.05;

    private static readonly int[] OvertoneSteps = [12, 19, 24];

    /// <summary>True for the kinds that play one note at a time.</summary>
    public static bool IsOnFor(AudioKind kind) => kind is AudioKind.Guitar or AudioKind.Bass or AudioKind.Voice;

    /// <summary>The notes without the overtones; every note is judged against all the found notes, also the ones that are left out.</summary>
    public static IReadOnlyList<BasicPitchNote> Apply(IReadOnlyList<BasicPitchNote> notes)
    {
        return notes.Where(note => !HasLouderNoteBelow(note, notes)).ToList();
    }

    private static bool HasLouderNoteBelow(BasicPitchNote note, IReadOnlyList<BasicPitchNote> notes)
    {
        return notes.Any(lower =>
            OvertoneSteps.Contains(note.Pitch - lower.Pitch)
            && Math.Abs(note.StartSeconds - lower.StartSeconds) <= StartToleranceSeconds
            && lower.Amplitude > note.Amplitude);
    }
}
