using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Keeps the techniques of notes the roll moves, copies or pastes only while they still make sense (FR-Q33, BR-GB46). A hammer-on, pull-off, shift
/// slide or legato slide leads to the next note on the same string. When alphaTab finishes the written bars it takes the mark off a note that has no
/// such note after it any more (it moved to another string or time, or the note after it did); <see cref="Dropped"/> finds those notes and returns
/// the one-line note that says so. Every other technique (palm mute, let ring, dead note, bend, vibrato, slide in and out marks) travels with the
/// note as it is.
/// </summary>
internal static class RollTechniqueKeeper
{
    /// <summary>The notes that lead to a following note by a mark (a hammer-on or pull-off, a shift or legato slide), taken before the bars are finished.</summary>
    public static List<(Note Note, bool IsHammer)> Linked(IEnumerable<Voice> voices) =>
        voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsHammerPullOrigin || IsSlide(note)).Select(note => (note, note.IsHammerPullOrigin)).ToList();

    /// <summary>
    /// Of the notes from <see cref="Linked"/>, those that lost their mark in the finishing (or kept it without a note to lead to) lose it for good;
    /// "" when none did, else one line saying how many.
    /// </summary>
    public static string Dropped(IEnumerable<(Note Note, bool IsHammer)> linkedBefore)
    {
        int hammers = 0;
        int slides = 0;
        foreach (var (note, wasHammer) in linkedBefore)
        {
            bool hammerLost = wasHammer && (!note.IsHammerPullOrigin || note.HammerPullDestination is null);
            bool slideLost = !wasHammer && (!IsSlide(note) || note.SlideTarget is null);
            hammers += hammerLost ? 1 : 0;
            slides += slideLost ? 1 : 0;
            note.IsHammerPullOrigin = hammerLost ? false : note.IsHammerPullOrigin;
            note.SlideOutType = slideLost ? SlideOutType.None : note.SlideOutType;
        }

        return Sentence(hammers, slides);
    }

    private static bool IsSlide(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static string Sentence(int hammers, int slides)
    {
        var parts = new List<string>();
        if (hammers > 0)
        {
            parts.Add(hammers == 1 ? "1 hammer-on or pull-off" : $"{hammers} hammer-ons and pull-offs");
        }

        if (slides > 0)
        {
            parts.Add(slides == 1 ? "1 slide" : $"{slides} slides");
        }

        return parts.Count == 0 ? "" : $"Dropped {string.Join(" and ", parts)}: no note on the same string follows any more.";
    }
}
