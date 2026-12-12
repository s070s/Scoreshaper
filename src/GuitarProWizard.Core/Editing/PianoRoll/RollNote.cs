using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One note as the piano roll sees it. A chain of tied notes is one RollNote, addressed by its first note, so
/// <see cref="Position"/> and <see cref="NoteKey"/> are the address of that note in the Editor's selection (<see cref="SelectedItem"/>).
/// Ticks are alphaTab ticks (a quarter note is 960).
/// </summary>
/// <param name="Position">The beat of the first note of the chain.</param>
/// <param name="NoteKey">Which note of the chord: the string number on a stringed staff, else the pitch.</param>
/// <param name="Pitch">The sounding MIDI pitch (capo and tuning included); the drum sound number on a drum staff.</param>
/// <param name="Start">Where the note sounds: the written start plus its exact timing offset.</param>
/// <param name="WrittenStart">Where the note is written, on the grid.</param>
/// <param name="WrittenTicks">The written length of the whole tie chain.</param>
/// <param name="SoundTicks">How long the note sounds (the exact MIDI length, else the written length).</param>
/// <param name="Velocity">The exact MIDI velocity, else the one the note's dynamics give.</param>
/// <param name="IsFaint">True for a voice other than the edited one: drawn faintly and not edited.</param>
public sealed record RollNote(
    BeatPosition Position,
    int NoteKey,
    int Pitch,
    long Start,
    long WrittenStart,
    int WrittenTicks,
    int SoundTicks,
    int Velocity,
    int? StringNumber,
    int? Fret,
    int Voice,
    bool IsFaint,
    bool IsTiedChain,
    bool InTuplet,
    bool IsGrace,
    bool IsDead,
    bool IsGhost,
    bool IsHarmonic,
    bool HasBend,
    bool HasVibrato)
{
    /// <summary>The selection item that addresses this note.</summary>
    public SelectedItem Item => new(Position, NoteKey);

    /// <summary>Reads the note; <paramref name="barStart"/> is the tick where its bar starts.</summary>
    internal static RollNote Of(Note note, long barStart, int editedVoice)
    {
        var beat = note.Beat;
        var performance = NotePerformances.Get(note);
        bool isStringed = beat.Voice.Bar.Staff.IsStringed;
        long writtenStart = barStart + (long)Math.Round(beat.DisplayStart);
        var position = BeatPosition.Of(beat);
        return new RollNote(
            position,
            Selection.NoteKey(note),
            MusicReader.SoundingPitch(note),
            writtenStart + (performance?.OffsetTicks ?? 0),
            writtenStart,
            NoteLength.WrittenTicks(note),
            NoteLength.SoundTicks(note),
            NoteFilter.VelocityOf(note),
            isStringed ? (int)note.String : null,
            isStringed ? (int)note.Fret : null,
            position.Voice,
            position.Voice != editedVoice,
            note.TieDestination is not null,
            beat.HasTuplet,
            beat.GraceType != GraceType.None,
            note.IsDead,
            note.IsGhost,
            note.HarmonicType != HarmonicType.None,
            note.HasBend,
            note.Vibrato != VibratoType.None);
    }
}
