using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Which hand plays a note on a keyboard track (FR-S03, BR-GC21): a note above middle C belongs to the right hand (the upper staff of a piano), a note
/// below it to the left hand (the lower staff), the same split the roll uses when it writes a keyboard track on two staves. The roll draws the two hands
/// in two colours; nothing is stored. Only keyboard tracks have hands in the roll.
/// </summary>
public static class RollHands
{
    /// <summary>Middle C, the first right-hand pitch (C4 as the roll names notes).</summary>
    public const int MiddleC = 60;

    /// <summary>True for the tracks whose roll colours the two hands.</summary>
    public static bool IsKeyboard(Track track) => RollSustainPedals.IsKeyboard(track);

    /// <summary>True when the note is played by the left hand: its pitch is below middle C.</summary>
    public static bool IsLeftHand(int pitch) => pitch < MiddleC;

    /// <summary>The staff a new note of the pitch goes to on a keyboard track with two staves (BR-GC21): 0 the upper one, 1 the lower one; null on every other track.</summary>
    public static int? StaffOfNewNote(Track track, int pitch)
    {
        if (!IsKeyboard(track) || track.Staves.Count != 2)
        {
            return null;
        }

        return IsLeftHand(pitch) ? 1 : 0;
    }
}

/// <summary>
/// Transposing instruments (FR-S11): a clarinet or a guitar sounds at another pitch than it is written. The roll's rows are sounding pitch (BR-GB40); with
/// "written pitch" its key column and note names show the pitch as the staff writes it, a view setting only.
/// </summary>
public static class RollWrittenPitch
{
    /// <summary>
    /// How many semitones the written pitch is above the sounding one on the staff: the staff's transposition (a note is written at the sounding pitch plus it)
    /// and its display shift (guitar and bass are written an octave above they sound). 0 on a drum staff and on any staff that is written as it sounds.
    /// </summary>
    public static int ShiftOf(Staff staff) => staff.IsPercussion ? 0 : (int)(staff.TranspositionPitch - staff.DisplayTranspositionPitch);
}
