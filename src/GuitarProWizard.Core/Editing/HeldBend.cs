using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a held note sounds like at its tie: the first note of the tie, and how high the bend and the whammy bar have left it (quarter tones).</summary>
internal sealed record HeldSound(Note First, double BendQuarters, double WhammyQuarters);

/// <summary>
/// A held note does not carry the height it sounds at: that stands on the note before it. Before its tie is cut, the height is read, and the note that is
/// struck then gets it as a flat bend (or a flat whammy bar move), so it sounds as it did. A note with a bend of its own is left as it is.
/// <see cref="TieRelease.DropCarriedMoves"/> takes such a move off again when the struck note also gets another pitch.
/// </summary>
internal static class HeldBend
{
    private const int EndOffset = 60;

    /// <summary>Must be called while the tie links still stand.</summary>
    public static HeldSound Read(Note held)
    {
        var first = held;
        double? bend = held.BendPoints is { Count: > 0 } ? 0 : null;
        double? whammy = held.Beat.WhammyBarPoints is { Count: > 0 } ? 0 : null;
        for (var before = held.TieOrigin; before is not null; before = before.TieOrigin)
        {
            first = before;
            bend ??= before.BendPoints is { Count: > 0 } points ? points[^1].Value : null;
            whammy ??= before.Beat.WhammyBarPoints is { Count: > 0 } move ? move[^1].Value : null;
        }

        return new HeldSound(first, bend ?? 0, whammy ?? 0);
    }

    /// <summary>Gives the struck note the height. Called after its tie is cut: the whammy bar is of the whole beat, so no note of it may stay held.</summary>
    public static void KeepHeight(Note struck, HeldSound sound)
    {
        if (sound.BendQuarters != 0 && struck.BendPoints is not { Count: > 0 })
        {
            struck.BendType = BendType.Prebend;
            struck.BendOrigin = null;
            struck.IsContinuedBend = false;
            struck.AddBendPoint(new BendPoint(0, sound.BendQuarters));
            struck.AddBendPoint(new BendPoint(EndOffset, sound.BendQuarters));
        }

        var beat = struck.Beat;
        bool isStillHeld = beat.Notes.Any(note => note.IsTieDestination);
        if (sound.WhammyQuarters != 0 && !isStillHeld && beat.WhammyBarPoints is not { Count: > 0 })
        {
            beat.AddWhammyBarPoint(new BendPoint(0, sound.WhammyQuarters));
            beat.AddWhammyBarPoint(new BendPoint(EndOffset, sound.WhammyQuarters));
        }
    }

    /// <summary>
    /// For a note that is struck in a copy or a part of the song, where <see cref="TieRelease"/> is not used: it gets the height and the exact loudness,
    /// and loses an exact length, which stood for the whole tie.
    /// </summary>
    public static void Strike(Note struck, HeldSound sound)
    {
        TieRelease.KeepVelocity(sound.First, struck);
        NoteLength.ForgetExactLength(struck);
        KeepHeight(struck, sound);
    }

    /// <summary>Gives back how the note and its beat are now, for a command that cuts ties without a <see cref="BeatSnapshot"/>.</summary>
    public static Action Remember(Note note)
    {
        var beat = note.Beat;
        bool hadBend = note.BendPoints is { Count: > 0 };
        var (bendType, bendOrigin, isContinued) = (note.BendType, note.BendOrigin, note.IsContinuedBend);
        bool hadWhammy = beat.WhammyBarPoints is { Count: > 0 };
        var (whammyType, isContinuedWhammy) = (beat.WhammyBarType, beat.IsContinuedWhammy);
        return () =>
        {
            if (!hadBend)
            {
                note.BendPoints?.Clear();
                note.MaxBendPoint = null;
                (note.BendType, note.BendOrigin, note.IsContinuedBend) = (bendType, bendOrigin, isContinued);
            }

            if (!hadWhammy)
            {
                beat.WhammyBarPoints?.Clear();
                beat.MaxWhammyPoint = null;
                beat.MinWhammyPoint = null;
                (beat.WhammyBarType, beat.IsContinuedWhammy) = (whammyType, isContinuedWhammy);
            }
        };
    }
}
