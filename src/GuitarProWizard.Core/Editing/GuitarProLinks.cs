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
/// The slides, hammer-ons and pull-offs a Guitar Pro file keeps now, for a command that puts bar lines into the music: <see cref="Take"/> before the
/// change, <see cref="TakeOffParted"/> when the bars are finished. Marks that were too far on already are left alone.
/// </summary>
internal sealed class KeptLinks
{
    private sealed record Kept(Note Note, Note Target, bool IsHammerPullOrigin, SlideOutType SlideOutType, bool KeepsTarget);

    private List<Kept> kept = [];

    /// <param name="beats">The beats whose notes are looked at.</param>
    /// <param name="keepsTarget">True for a mark that also goes when it would lead to another note than now.</param>
    public static KeptLinks Take(IEnumerable<Beat> beats, Func<Note, Note, bool>? keepsTarget = null)
    {
        var links = new KeptLinks();
        foreach (var note in beats.Where(beat => beat.Voice.Bar.Staff.IsStringed).SelectMany(beat => beat.Notes).Where(HasMark))
        {
            var target = Note.NextNoteOnSameLine(note);
            if (target is not null && GuitarProLinks.Keeps(note, target))
            {
                links.kept.Add(new Kept(note, target, note.IsHammerPullOrigin, note.SlideOutType, keepsTarget?.Invoke(note, target) == true));
            }
        }

        return links;
    }

    /// <summary>Leaves out the marks another rule has taken off (and counted) since <see cref="Take"/>.</summary>
    public void LeaveOutTakenOff() => kept = [.. kept.Where(entry => HasMark(entry.Note))];

    /// <summary>
    /// Takes off the marks whose second note is too far on now, or is another one where that counts, and those the finishing of the bars dropped. Returns
    /// their notes; <see cref="GiveBack"/> gives the marks back.
    /// </summary>
    public List<Note> TakeOffParted()
    {
        kept = [.. kept.Where(IsParted)];
        foreach (var entry in kept)
        {
            entry.Note.IsHammerPullOrigin = false;
            entry.Note.SlideOutType = IsSlide(entry.Note.SlideOutType) ? SlideOutType.None : entry.Note.SlideOutType;
        }

        return [.. kept.Select(entry => entry.Note)];
    }

    public void GiveBack()
    {
        foreach (var entry in kept)
        {
            entry.Note.IsHammerPullOrigin = entry.IsHammerPullOrigin;
            entry.Note.SlideOutType = entry.SlideOutType;
        }
    }

    private static bool IsParted(Kept entry)
    {
        bool isDropped = entry.IsHammerPullOrigin != entry.Note.IsHammerPullOrigin || IsSlide(entry.SlideOutType) != IsSlide(entry.Note.SlideOutType);
        var target = Note.NextNoteOnSameLine(entry.Note);
        return isDropped || !GuitarProLinks.Keeps(entry.Note, target) || (entry.KeepsTarget && target != entry.Target);
    }

    private static bool HasMark(Note note) => note.IsHammerPullOrigin || IsSlide(note.SlideOutType);

    private static bool IsSlide(SlideOutType slide) => slide is SlideOutType.Shift or SlideOutType.Legato;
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
