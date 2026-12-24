using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The marks finishing a bar may take from a note a command never touched: a hammer-on or pull-off whose second note is gone, a slide out whose target is gone,
/// and a tie whose start is gone. A command records them before it changes anything, and its Undo writes them back before it finishes the bars.
/// </summary>
internal sealed class NoteMarks
{
    private readonly List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType, bool IsTieDestination)> saved;

    private NoteMarks(IEnumerable<Note> notes) => saved = [.. notes.Select(note => (note, note.IsHammerPullOrigin, note.SlideOutType, note.IsTieDestination))];

    /// <summary>The marks of the notes of the bars and of the bars around them: finishing reaches one bar back, and links ties up to two bars on.</summary>
    public static NoteMarks Take(IEnumerable<Bar> bars)
    {
        var around = bars.SelectMany(bar => new[] { bar.PreviousBar, bar, bar.NextBar, bar.NextBar?.NextBar }).OfType<Bar>().Distinct();
        return new NoteMarks(around.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes));
    }

    public void Restore()
    {
        foreach (var (note, isHammerPullOrigin, slideOutType, isTieDestination) in saved)
        {
            note.IsHammerPullOrigin = isHammerPullOrigin;
            note.SlideOutType = slideOutType;
            note.IsTieDestination = isTieDestination;
        }
    }
}
