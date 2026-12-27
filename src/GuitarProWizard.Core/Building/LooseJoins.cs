using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Hammer-ons, pull-offs, shift slides and legato slides that no longer lead to the note they led to before a change: alphaTab would join them to
/// whatever note follows on the string.
/// </summary>
public static class LooseJoins
{
    /// <summary>The note a hammer-on, pull-off or slide of this note leads to; null without such a mark.</summary>
    public static Note? TargetOf(Note note)
    {
        if (note.IsHammerPullOrigin)
        {
            return note.HammerPullDestination;
        }

        return IsSlide(note) ? note.SlideTarget : null;
    }

    /// <summary>
    /// For a change that is about to part a note from the note it leads to: takes mark and link off the first note now, so finishing the bars cannot
    /// join it to a later note on the string. Gives back how many marks were taken off.
    /// </summary>
    public static int Cut(Note from)
    {
        int count = 0;
        if (from.IsHammerPullOrigin)
        {
            CutHammerPull(from);
            count++;
        }

        if (IsSlide(from))
        {
            CutSlide(from);
            count++;
        }

        return count;
    }

    /// <summary>
    /// <paramref name="joins"/> are the notes with a mark and the note each has to lead to now (the written copy of the old one). A note that leads
    /// elsewhere, or to a note that was taken out, loses mark and link; when the first note was taken out, the note that stays forgets it. Gives back
    /// how many marks were taken off.
    /// </summary>
    public static int TakeOff(IEnumerable<(Note From, Note To)> joins)
    {
        int count = 0;
        foreach (var (from, to) in joins)
        {
            if (!from.Beat.Notes.Contains(from))
            {
                Forget(from, to);
                continue;
            }

            bool isGone = !to.Beat.Notes.Contains(to);
            if (from.IsHammerPullOrigin && (isGone || from.HammerPullDestination != to))
            {
                CutHammerPull(from);
                count++;
            }

            if (IsSlide(from) && (isGone || from.SlideTarget != to))
            {
                CutSlide(from);
                count++;
            }
        }

        return count;
    }

    /// <summary>The one line about the marks that were taken off; "" when there are none.</summary>
    public static string Sentence(int count) => count switch
    {
        0 => "",
        1 => "Dropped 1 slide or hammer-on that lost its next note.",
        _ => $"Dropped {count} slides or hammer-ons that lost their next note.",
    };

    private static bool IsSlide(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static void CutHammerPull(Note from)
    {
        Forget(from, from.HammerPullDestination);
        from.IsHammerPullOrigin = false;
        from.HammerPullDestination = null;
    }

    private static void CutSlide(Note from)
    {
        Forget(from, from.SlideTarget);
        from.SlideOutType = SlideOutType.None;
        from.SlideTarget = null;
    }

    private static void Forget(Note from, Note? target)
    {
        if (target is null)
        {
            return;
        }

        if (target.HammerPullOrigin == from)
        {
            target.HammerPullOrigin = null;
        }

        if (target.SlideOrigin == from)
        {
            target.SlideOrigin = null;
        }
    }
}
