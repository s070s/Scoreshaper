using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML writes a legato slide as a slide with a slur over the same two notes. alphaTab reads every slide as a shift slide and keeps the slur, so
/// such a slide is made legato here and its slur taken off.
/// </summary>
internal static class MusicXmlLegatoSlideFixer
{
    public static void Fix(Score score)
    {
        var changedBars = new HashSet<Bar>();
        foreach (var note in Building.ScoreFacts.AllNotes(score).Where(IsSlurredSlide).ToList())
        {
            var target = note.SlideTarget!;
            note.SlideOutType = SlideOutType.Legato;
            note.SlurDestination = null;
            target.SlurOrigin = null;
            target.IsSlurDestination = false;
            changedBars.Add(note.Beat.Voice.Bar);
        }

        if (changedBars.Count > 0)
        {
            // A legato slide has an arc, which alphaTab draws from its own links.
            NoteLinks.RedrawArcs([.. changedBars], ScoreReader.CreateAlphaTabSettings());
        }
    }

    private static bool IsSlurredSlide(Note note) =>
        note.SlideOutType == SlideOutType.Shift && note.SlideTarget is { } target && ReferenceEquals(note.SlurDestination, target);
}
