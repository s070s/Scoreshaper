using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marks finishing a bar may take from a note a command never touched: a hammer-on or pull-off whose second note is gone, a slide out whose target is gone,
/// and a tie whose start is gone. The slide target goes with them: without strings alphaTab cannot find it again.
/// A command records them before it changes anything, and its Undo writes them back before it finishes the bars.
/// Finishing also drops a tie that reaches further back than one beat and reshapes some bend curves of an opened song; an Undo that must give these
/// back takes them with <c>keepsLinks</c> and calls <see cref="RestoreAfterFinishing"/> when the bars are finished.
/// </summary>
internal sealed class NoteMarks
{
    private readonly List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType, Note? SlideTarget, bool IsTieDestination)> saved;

    private readonly List<(Note Note, Note Origin)> ties;
    private readonly List<(Note Note, BendType Type, List<(BendPoint Point, double Offset, double Value)> Points)> bends;

    private NoteMarks(IReadOnlyList<Note> notes, bool keepsLinks)
    {
        saved = [.. notes.Select(note => (note, note.IsHammerPullOrigin, note.SlideOutType, note.SlideTarget, note.IsTieDestination))];
        // Every beat snapshot takes marks, and none of them needs these.
        IReadOnlyList<Note> linked = keepsLinks ? notes : [];
        ties = [.. linked.Where(note => note.IsTieDestination && note.TieOrigin is not null).Select(note => (note, note.TieOrigin!))];
        bends = [.. linked.Where(note => note.BendPoints is { Count: > 0 })
            .Select(note => (note, note.BendType, note.BendPoints!.Select(point => (point, point.Offset, point.Value)).ToList()))];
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
    }

    /// <summary>Puts back the ties, with both links, and the bend curves. Call it after the last finishing of the bars.</summary>
    public void RestoreAfterFinishing()
    {
        foreach (var (note, origin) in ties)
        {
            note.IsTieDestination = true;
            note.TieOrigin = origin;
            origin.TieDestination = note;
        }

        foreach (var (note, type, points) in bends)
        {
            note.BendType = type;
            var curve = note.BendPoints!;
            curve.Clear();
            foreach (var (point, offset, value) in points)
            {
                point.Offset = offset;
                point.Value = value;
                curve.Add(point);
            }
        }
    }
}
