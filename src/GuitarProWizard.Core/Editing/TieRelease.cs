using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Takes the ties off notes so a direct edit (a new length, a rest, a delete) can change them instead of being refused.
/// A released note keeps its string and fret, and the height a bend had brought it to (<see cref="HeldBend"/>), so it sounds the same, only no longer held.
/// A command saves <see cref="Partners"/> in its undo snapshot as well: their tie links change too.
/// </summary>
public static class TieRelease
{
    /// <summary>The note is held from the note before or into the note after.</summary>
    public static bool IsTied(Note note) => note.IsTieDestination || note.TieOrigin is not null || note.TieDestination is not null;

    /// <summary>A note of the beat is tied.</summary>
    public static bool IsTied(Beat beat) => beat.Notes.Any(IsTied);

    /// <summary>
    /// The beats at the other end of the ties of these beats' notes, and of the first note of each tie (its exact length is cleared when the tie is
    /// cut), without the beats themselves (they may be in other bars).
    /// </summary>
    public static List<Beat> Partners(IEnumerable<Beat> beats)
    {
        var own = beats.ToHashSet();
        return own.SelectMany(beat => beat.Notes)
            .SelectMany(PartnersOf)
            .Select(partner => partner.Beat)
            .Where(partner => !own.Contains(partner))
            .Distinct()
            .ToList();
    }

    /// <summary>The notes the note is tied to on both sides, and the first note of its tie (more than one note back in a long tie).</summary>
    public static IEnumerable<Note> PartnersOf(Note note) =>
        new[] { note.TieOrigin, note.TieDestination, note.TieOrigin is null ? null : SkipRules.FirstOfTie(note) }.OfType<Note>();

    /// <summary>Takes every tie off the beat's notes, on both sides.</summary>
    public static void Release(Beat beat)
    {
        foreach (var note in beat.Notes)
        {
            Release(note);
        }
    }

    /// <summary>Takes the note's ties off on both sides: from the note before and into the note after.</summary>
    public static void Release(Note note)
    {
        ReleaseFromBefore(note);
        ReleaseToAfter(note);
    }

    /// <summary>The note is no longer held from the note before it.</summary>
    public static void ReleaseFromBefore(Note note)
    {
        var height = note.TieOrigin is null ? null : HeldBend.Read(note);
        if (note.TieOrigin is not null)
        {
            KeepVelocity(SkipRules.FirstOfTie(note), note);
            // The tie is written shorter now, and what the released note carried was never heard.
            NoteLength.ForgetExactLength(SkipRules.FirstOfTie(note));
            NoteLength.ForgetExactLength(note);
            note.TieOrigin.TieDestination = null;
        }

        note.TieOrigin = null;
        note.IsTieDestination = false;
        if (height is not null)
        {
            HeldBend.KeepHeight(note, height);
        }
    }

    /// <summary>
    /// For a held note that is now struck with another pitch: a bend or whammy bar move that only went on from the note before goes, as it would start
    /// away from the new note. One that starts at the pitch stays. Called after the ties are released.
    /// </summary>
    public static void DropCarriedMoves(Note note)
    {
        if (note.BendPoints is { Count: > 0 } bend && bend[0].Value != 0)
        {
            BendSlideExclusion.ClearBend(note);
        }

        var beat = note.Beat;
        bool isStillHeld = beat.Notes.Any(other => other.IsTieDestination);
        if (!isStillHeld && beat.WhammyBarPoints is { Count: > 0 } move && move[0].Value != 0)
        {
            WhammyCommand.Clear(beat);
        }
    }

    /// <summary>The note after is no longer held from this note.</summary>
    public static void ReleaseToAfter(Note note)
    {
        var after = note.TieDestination;
        if (after is not null)
        {
            var height = HeldBend.Read(after);
            KeepVelocity(SkipRules.FirstOfTie(note), after);
            NoteLength.ForgetExactLength(SkipRules.FirstOfTie(note));
            NoteLength.ForgetExactLength(after);
            after.TieOrigin = null;
            after.IsTieDestination = false;
            HeldBend.KeepHeight(after, height);
        }

        note.TieDestination = null;
    }

    /// <summary>
    /// A held note that is struck now keeps the loudness of the note that was struck for it: its exact velocity, when it has none of its own.
    /// The start and the length stay with the first attack.
    /// </summary>
    internal static void KeepVelocity(Note first, Note struck)
    {
        var values = NotePerformances.Get(struck) ?? new NotePerformance();
        if (values.Velocity is null && NotePerformances.Get(first)?.Velocity is { } velocity)
        {
            NotePerformances.Set(struck, values with { Velocity = velocity });
        }
    }
}
