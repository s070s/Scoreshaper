using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marks finishing a bar may take from a note a command never touched: a hammer-on or pull-off whose second note is gone, a slide out whose target is gone,
/// and a tie whose start is gone. The slide target goes with them: without strings alphaTab cannot find it again.
/// A command records them before it changes anything, and its Undo writes them back before it finishes the bars.
/// </summary>
internal sealed class NoteMarks
{
    private readonly List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType, Note? SlideTarget, bool IsTieDestination)> saved;

    private NoteMarks(IEnumerable<Note> notes) => saved = [.. notes.Select(note => (note, note.IsHammerPullOrigin, note.SlideOutType, note.SlideTarget, note.IsTieDestination))];

    /// <summary>The marks of the notes of the bars and of the bars around them: finishing checks slides and hammer-ons up to three bars back and on.</summary>
    public static NoteMarks Take(IEnumerable<Bar> bars)
    {
        var around = bars.SelectMany(Around).Distinct();
        return new NoteMarks(around.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));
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
}
