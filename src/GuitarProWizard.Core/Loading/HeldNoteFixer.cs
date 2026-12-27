using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The kind of a harmonic and the x of a muted note belong to the whole held note. Guitar Pro 3 to 5 write them on the first part only, and alphaTab
/// copies neither to the held parts, which then look like plain frets: drawn, named and split as another note, and struck as one when the tie goes.
/// </summary>
public static class HeldNoteFixer
{
    /// <summary>Gives every held note of the song the marks of the first note of its tie.</summary>
    public static void Fix(Score score)
    {
        foreach (var note in ScoreFacts.AllNotes(score).Where(note => note.IsTieDestination))
        {
            HandOn(MusicReader.TieStart(note), note);
        }
    }

    /// <summary>
    /// The held note takes the harmonic and the x of the first note. A drum hit takes nothing, and a held part with a harmonic of its own (a note that
    /// turns into feedback) stays as it is. True when something changed.
    /// </summary>
    public static bool HandOn(Note first, Note held)
    {
        if (held.IsPercussion || held.HarmonicType != HarmonicType.None)
        {
            return false;
        }

        bool takesHarmonic = first.HarmonicType != HarmonicType.None;
        bool takesMute = first.IsDead && !held.IsDead;
        if (takesHarmonic)
        {
            held.HarmonicType = first.HarmonicType;
            held.HarmonicValue = first.HarmonicValue;
        }

        if (takesMute)
        {
            held.IsDead = true;
        }

        return takesHarmonic || takesMute;
    }
}
