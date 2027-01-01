using AlphaTab.Model;

namespace GuitarProWizard.Core.Pitch;

/// <summary>Which notes a finger has to hold down: an open string cannot be bent, shaken or slid.</summary>
internal static class FingerNeed
{
    /// <summary>
    /// True for a note that did not stand on an open string and has a bend that rises, note vibrato, a slide that starts on it or a slide in
    /// from below. The note a slide comes down to, and a slide in from above, may well stand on an open string.
    /// </summary>
    public static bool Of(Note note) => note.IsStringed && !note.IsDead && note.Fret > 0
        && (HasRisingBend(note) || note.Vibrato != VibratoType.None || StartsSlide(note) || note.SlideInType == SlideInType.IntoFromBelow);

    private static bool HasRisingBend(Note note) => note.BendPoints is { } points && points.Any(point => point.Value > 0);

    private static bool StartsSlide(Note note) =>
        note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato or SlideOutType.OutUp or SlideOutType.OutDown;
}
