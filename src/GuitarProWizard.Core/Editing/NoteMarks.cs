using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marks finishing a bar may take from a note a command never touched: a hammer-on or pull-off whose second note is gone, a slide out whose target is gone,
/// and a tie whose start is gone. The slide target goes with them: without strings alphaTab cannot find it again. And the harmonic and x that finishing
/// gives a note which became a held one.
/// A command records them before it changes anything, and its Undo writes them back before it finishes the bars.
/// Finishing keeps a tie only while both its links are there; an Undo of a command that takes ties off (new rests before a held note, deleted bars) takes
/// them with <c>keepsLinks</c> and calls <see cref="RestoreAfterFinishing"/> when the bars are finished.
/// </summary>
internal sealed class NoteMarks
{
    private readonly List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType, Note? SlideTarget, bool IsTieDestination)> saved;

    private readonly List<(Note Note, HarmonicType Type, double Value, bool IsDead)> heldMarks;

    private readonly List<(Note Note, Note Origin)> ties;

    private NoteMarks(IReadOnlyList<Note> notes, bool keepsLinks)
    {
        saved = [.. notes.Select(note => (note, note.IsHammerPullOrigin, note.SlideOutType, note.SlideTarget, note.IsTieDestination))];
        heldMarks = [.. notes.Select(note => (note, note.HarmonicType, note.HarmonicValue, note.IsDead))];
        // Every beat snapshot takes marks, and none of them needs these.
        IReadOnlyList<Note> linked = keepsLinks ? notes : [];
        ties = [.. linked.Where(note => note.IsTieDestination && note.TieOrigin is not null).Select(note => (note, note.TieOrigin!))];
    }

    /// <summary>The marks of the notes of the bars and of the bars around them: finishing checks slides and hammer-ons up to three bars back and on.</summary>
    public static NoteMarks Take(IEnumerable<Bar> bars, bool keepsLinks = false)
    {
        var around = bars.SelectMany(Around).Distinct();
        return new NoteMarks([.. around.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)], keepsLinks);
    }

    private static IEnumerable<Bar> Around(Bar bar)
    {
        var bars = bar.Staff.Bars;
        int first = Math.Max((int)bar.Index - NoteLinks.ReachInBars, 0);
        int last = Math.Min((int)bar.Index + NoteLinks.ReachInBars, bars.Count - 1);
        return Enumerable.Range(first, Math.Max(last - first + 1, 0)).Select(index => bars[index]).Append(bar);
    }

    public void Restore()
    {
        foreach (var (note, isHammerPullOrigin, slideOutType, slideTarget, isTieDestination) in saved)
        {
            note.IsHammerPullOrigin = isHammerPullOrigin;
            note.SlideOutType = slideOutType;
            note.SlideTarget = slideTarget;
            note.IsTieDestination = isTieDestination;
        }

        foreach (var (note, type, value, isDead) in heldMarks)
        {
            note.HarmonicType = type;
            note.HarmonicValue = value;
            note.IsDead = isDead;
        }
    }

    /// <summary>Puts back the ties, with both links. Call it after the last finishing of the bars.</summary>
    public void RestoreAfterFinishing()
    {
        foreach (var (note, origin) in ties)
        {
            note.IsTieDestination = true;
            note.TieOrigin = origin;
            origin.TieDestination = note;
        }
    }
}
