using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Keeps the techniques of notes the roll moves, copies or pastes only while they still make sense (FR-Q33, BR-GB46). A hammer-on, pull-off, shift
/// slide or legato slide leads to the next note on the same string. When alphaTab finishes the written bars it takes the mark off a note that has no
/// such note after it any more (it moved to another string or time, or the note after it did), and a Guitar Pro file keeps none that reaches past the first
/// beat of the next bar (<see cref="GuitarProLinks"/>); <see cref="Dropped"/> finds those notes and counts
/// them for the one line of <see cref="Building.LooseJoins.Sentence"/>. Every other technique (palm mute, let ring, dead note, bend, vibrato, slide in and out marks) travels with the
/// note as it is.
/// </summary>
internal static class RollTechniqueKeeper
{
    /// <summary>The notes that lead to a following note by a mark (a hammer-on or pull-off, a shift or legato slide), taken before the bars are finished.</summary>
    public static List<(Note Note, bool IsHammer)> Linked(IEnumerable<Voice> voices) =>
        voices.SelectMany(WithTheBarBefore).Distinct().SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsHammerPullOrigin || IsSlide(note)).Select(note => (note, note.IsHammerPullOrigin)).ToList();

    // A mark in the bar before may lead into a changed bar.
    private static IEnumerable<Voice> WithTheBarBefore(Voice voice)
    {
        int before = (int)voice.Bar.Index - 1;
        if (before >= 0 && voice.Bar.Staff.Bars[before].Voices.ElementAtOrDefault((int)voice.Index) is { } earlier)
        {
            yield return earlier;
        }

        yield return voice;
    }

    /// <summary>
    /// Of the notes from <see cref="Linked"/>, those that lost their mark in the finishing (or kept it without a note to lead to) lose it for good;
    /// gives back how many did.
    /// </summary>
    public static int Dropped(IEnumerable<(Note Note, bool IsHammer)> linkedBefore)
    {
        int count = 0;
        foreach (var (note, wasHammer) in linkedBefore)
        {
            bool hammerLost = wasHammer && (!note.IsHammerPullOrigin || !GuitarProLinks.Keeps(note, note.HammerPullDestination));
            bool slideLost = !wasHammer && (!IsSlide(note) || !GuitarProLinks.Keeps(note, note.SlideTarget));
            count += (hammerLost ? 1 : 0) + (slideLost ? 1 : 0);
            note.IsHammerPullOrigin = hammerLost ? false : note.IsHammerPullOrigin;
            note.SlideOutType = slideLost ? SlideOutType.None : note.SlideOutType;
        }

        return count;
    }

    private static bool IsSlide(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;
}

/// <summary>Counts the notes that stopped being harmonics when they were written, each once, and says so with the reason.</summary>
internal sealed class HarmonicLosses
{
    private readonly HashSet<PlacedNote> pitchChanged = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<PlacedNote> otherPlace = new(ReferenceEqualityComparer.Instance);

    public void Count(PlacedNote note) => (note.TemplatePitch == note.Pitch ? otherPlace : pitchChanged).Add(note);

    /// <summary>"" when no harmonic was lost.</summary>
    public string Sentence => string.Join(" ", new[]
    {
        SentenceFor(pitchChanged.Count, "its pitch changed", "their pitch changed"),
        SentenceFor(otherPlace.Count, "it does not ring from the same fret here", "they do not ring from the same frets here"),
    }.Where(text => text.Length > 0));

    private static string SentenceFor(int count, string reasonForOne, string reasonForMore)
    {
        if (count == 0)
        {
            return "";
        }

        return count == 1 ? $"1 harmonic became a plain note, because {reasonForOne}." : $"{count} harmonics became plain notes, because {reasonForMore}.";
    }
}
