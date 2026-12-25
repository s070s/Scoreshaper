using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// How far a slide, hammer-on or pull-off reaches in a Guitar Pro file. alphaTab links the mark to its second note when it reads the file, bar by bar,
/// before the beats of the next bar are chained: it finds a note in the same bar, or on the first beat of the next bar, and drops the mark otherwise.
/// </summary>
internal static class GuitarProLinks
{
    /// <summary>Whether the file keeps a mark that leads from the note to <paramref name="target"/>, the note the mark's own search finds (null = none).</summary>
    public static bool Keeps(Note note, Note? target)
    {
        if (target is null)
        {
            return false;
        }

        int barsAhead = (int)(target.Beat.Voice.Bar.Index - note.Beat.Voice.Bar.Index);
        return barsAhead == 0 || (barsAhead == 1 && target.Beat.Index == 0);
    }
}

/// <summary>
/// The hammer-ons, pull-offs, shift slides and legato slides of the bar before a place where new bars go in. New bars may push their second note too far
/// on for a Guitar Pro file, and alphaTab itself drops a mark while three or more new bars are still empty.
/// </summary>
internal sealed class LeadingMarks
{
    private readonly List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType)> saved;

    private LeadingMarks(List<(Note Note, bool IsHammerPullOrigin, SlideOutType SlideOutType)> saved) => this.saved = saved;

    /// <summary>The marks of every staff's bar at <paramref name="barIndex"/>, read before the new bars go in; none when there is no such bar.</summary>
    public static LeadingMarks Take(Score score, int barIndex)
    {
        var notes = BarLayout.StavesOf(score).Where(staff => staff.IsStringed && barIndex >= 0 && barIndex < staff.Bars.Count)
            .SelectMany(staff => staff.Bars[barIndex].Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        return new LeadingMarks([.. notes.Where(note => note.IsHammerPullOrigin || IsSlide(note.SlideOutType)).Select(note => (note, note.IsHammerPullOrigin, note.SlideOutType))]);
    }

    /// <summary>Gives the notes their marks again; the bars need finishing afterwards, which links them.</summary>
    public void GiveBack()
    {
        foreach (var (note, isHammerPullOrigin, slideOutType) in saved)
        {
            note.IsHammerPullOrigin = isHammerPullOrigin;
            note.SlideOutType = slideOutType;
        }
    }

    /// <summary>Takes off the marks a Guitar Pro file cannot keep now; the sentence that says so, or "".</summary>
    public string TakeOffFar()
    {
        var far = saved.Select(entry => entry.Note).Where(note => !GuitarProLinks.Keeps(note, Note.NextNoteOnSameLine(note))).ToList();
        foreach (var note in far)
        {
            note.IsHammerPullOrigin = false;
            note.SlideOutType = IsSlide(note.SlideOutType) ? SlideOutType.None : note.SlideOutType;
        }

        if (far.Count == 0)
        {
            return "";
        }

        int barNumber = (int)far[0].Beat.Voice.Bar.Index + 1;
        return far.Count == 1
            ? $"1 slide, hammer-on or pull-off in bar {barNumber} was taken off, because its note is now too far on for a Guitar Pro file."
            : $"{far.Count} slides, hammer-ons or pull-offs in bar {barNumber} were taken off, because their notes are now too far on for a Guitar Pro file.";
    }

    private static bool IsSlide(SlideOutType slide) => slide is SlideOutType.Shift or SlideOutType.Legato;
}
