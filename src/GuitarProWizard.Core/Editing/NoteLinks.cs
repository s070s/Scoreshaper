using AlphaTab;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The links from a note to a later one: slides, hammer-ons and pull-offs, and the arcs alphaTab draws for them. alphaTab's finishing only ever adds
/// them, so after an edit a link could still lead to a note that is gone or moved. BarRules.Finish checks them here, around the finished bars only.
/// </summary>
internal static class NoteLinks
{
    // alphaTab looks for the note a slide or hammer-on leads to up to this many bars ahead.
    internal const int ReachInBars = 3;

    /// <summary>Before the bars are finished: drops the links that are not good any more and links the notes again. Good links stay.</summary>
    public static void DropStale(IReadOnlyList<Bar> bars)
    {
        foreach (var (staff, indexes) in BarsAround(bars))
        {
            ChainBeatsOf(staff, indexes);
            var notes = NotesIn(staff, indexes).ToList();
            foreach (var note in notes)
            {
                CheckSlide(note);
                CheckHammerOn(note);
            }

            DropMarksTheFileCannotKeep(bars.Where(bar => bar.Staff == staff), notes);
            notes.ForEach(DropLostOrigins);
        }
    }

    /// <summary>
    /// A note before the finished bars can now lead to a note too far on for a Guitar Pro file (its second note was deleted or moved), and the song could
    /// not be saved. Its hammer-on, pull-off or slide goes. The finished bars are left alone: a command may still be filling them.
    /// </summary>
    private static void DropMarksTheFileCannotKeep(IEnumerable<Bar> finished, IReadOnlyList<Note> notes)
    {
        int firstFinished = (int)finished.Min(bar => bar.Index);
        foreach (var note in notes.Where(note => IsStringed(note) && note.Beat.Voice.Bar.Index < firstFinished))
        {
            if (note.HammerPullDestination is { } hammered && !GuitarProLinks.Keeps(note, hammered))
            {
                hammered.HammerPullOrigin = null;
                note.HammerPullDestination = null;
                note.IsHammerPullOrigin = false;
            }

            if (note.SlideTarget is { } slidTo && !GuitarProLinks.Keeps(note, slidTo))
            {
                slidTo.SlideOrigin = null;
                note.SlideTarget = null;
                note.SlideOutType = SlideOutType.None;
            }
        }
    }

    /// <summary>After the bars are finished: takes every arc off the bars around them and sets the ones their links still give, as opening the song does.</summary>
    public static void RedrawArcs(IReadOnlyList<Bar> bars, AlphaTab.Settings settings)
    {
        foreach (var (staff, indexes) in BarsAround(bars))
        {
            AddBarsOfReachingLinks(staff, indexes);
            ChainBeatsOf(staff, indexes);
            var beats = indexes.SelectMany(index => staff.Bars[index].Voices).SelectMany(voice => voice.Beats).ToList();
            beats.ForEach(ClearArcs);
            beats.ForEach(beat => SetArcs(beat, settings));
        }
    }

    /// <summary>Whether the note is still in its beat, voice, bar and staff.</summary>
    internal static bool IsInSong(Note note) => note.Beat.Notes.Contains(note) && IsInSong(note.Beat);

    internal static bool IsInSong(Beat beat)
    {
        var voice = beat.Voice;
        var bar = voice.Bar;
        var bars = bar.Staff.Bars;
        int index = (int)bar.Index;
        return index < bars.Count && bars[index] == bar && bar.Voices.Contains(voice) && voice.Beats.Contains(beat);
    }

    /// <summary>Per staff, the indexes of the bars and of the bars a link from or to them can start or end in, in order.</summary>
    private static IEnumerable<(Staff Staff, SortedSet<int> Indexes)> BarsAround(IReadOnlyList<Bar> bars)
    {
        foreach (var group in bars.GroupBy(bar => bar.Staff))
        {
            var staff = group.Key;
            var indexes = new SortedSet<int>();
            foreach (var bar in group)
            {
                int first = Math.Max((int)bar.Index - ReachInBars, 0);
                int last = Math.Min((int)bar.Index + ReachInBars, staff.Bars.Count - 1);
                for (int index = first; index <= last; index++)
                {
                    indexes.Add(index);
                }
            }

            yield return (staff, indexes);
        }
    }

    // The next note on a string is found along the beats' links, which only the finished bars are sure to have.
    private static void ChainBeatsOf(Staff staff, IEnumerable<int> indexes)
    {
        foreach (var voice in indexes.SelectMany(index => staff.Bars[index].Voices))
        {
            BarRules.ChainBeats(voice);
        }
    }

    private static IEnumerable<Note> NotesIn(Staff staff, IEnumerable<int> indexes) =>
        indexes.SelectMany(index => staff.Bars[index].Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);

    private static bool IsSlide(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static bool IsStringed(Note note) => note.Beat.Voice.Bar.Staff.IsStringed;

    /// <summary>
    /// A slide is good while its target is in the song and, on strings, still the next note on the string. Without strings only a lost target goes:
    /// the MusicXML reader makes these links itself and alphaTab could not find them again.
    /// </summary>
    private static void CheckSlide(Note note)
    {
        if (note.SlideTarget is { } target && (!IsSlide(note) || !IsInSong(target) || (IsStringed(note) && Note.NextNoteOnSameLine(note) != target)))
        {
            if (target.SlideOrigin == note)
            {
                target.SlideOrigin = null;
            }

            note.SlideTarget = null;
        }

        if (!IsSlide(note))
        {
            return;
        }

        // A bar that is not finished keeps a slide without a target, which the MIDI writer cannot write.
        note.SlideTarget ??= Note.NextNoteOnSameLine(note);
        if (note.SlideTarget is null)
        {
            note.SlideOutType = SlideOutType.None;
            return;
        }

        note.SlideTarget.SlideOrigin = note;
    }

    private static void CheckHammerOn(Note note)
    {
        if (note.HammerPullDestination is { } destination
            && (!note.IsHammerPullOrigin || !IsInSong(destination) || (IsStringed(note) && Note.FindHammerPullDestination(note) != destination)))
        {
            if (destination.HammerPullOrigin == note)
            {
                destination.HammerPullOrigin = null;
            }

            note.HammerPullDestination = null;
        }

        if (!note.IsHammerPullOrigin || !IsStringed(note))
        {
            return;
        }

        note.HammerPullDestination ??= Note.FindHammerPullDestination(note);
        if (note.HammerPullDestination is null)
        {
            note.IsHammerPullOrigin = false;
            return;
        }

        note.HammerPullDestination.HammerPullOrigin = note;
    }

    /// <summary>A note must not wait for a note that no longer leads to it: the MIDI writer gives the end of a legato slide no sound of its own.</summary>
    private static void DropLostOrigins(Note note)
    {
        if (note.SlideOrigin is { } slide && (slide.SlideTarget != note || !IsInSong(slide)))
        {
            note.SlideOrigin = null;
        }

        if (note.HammerPullOrigin is { } hammer && (hammer.HammerPullDestination != note || !IsInSong(hammer)))
        {
            note.HammerPullOrigin = null;
        }
    }

    /// <summary>The note the arc of this note leads to: that of its hammer-on or pull-off, or of its legato slide.</summary>
    private static Note? ArcTarget(Note note)
    {
        if (note.IsHammerPullOrigin && note.HammerPullDestination is { } destination)
        {
            return destination;
        }

        return note.SlideOutType == SlideOutType.Legato ? note.SlideTarget : null;
    }

    /// <summary>A chain of hammer-ons has one arc from its first to its last note, so a bar with a link into the bars belongs to them too.</summary>
    private static void AddBarsOfReachingLinks(Staff staff, SortedSet<int> indexes)
    {
        var toCheck = new Queue<int>(indexes);
        while (toCheck.TryDequeue(out int index))
        {
            var reached = NotesIn(staff, [index]).Select(ArcTarget).OfType<Note>().Select(target => (int)target.Beat.Voice.Bar.Index);
            var before = Enumerable.Range(Math.Max(index - ReachInBars, 0), Math.Min(index, ReachInBars)).Where(earlier => ReachesInto(staff, earlier, index));
            foreach (int found in reached.Concat(before).ToList())
            {
                if (indexes.Add(found))
                {
                    toCheck.Enqueue(found);
                }
            }
        }
    }

    private static bool ReachesInto(Staff staff, int from, int bar) =>
        NotesIn(staff, [from]).Select(ArcTarget).OfType<Note>().Any(target => target.Beat.Voice.Bar.Index >= bar);

    private static void ClearArcs(Beat beat)
    {
        beat.IsEffectSlurOrigin = false;
        beat.EffectSlurOrigin = null;
        beat.EffectSlurDestination = null;
        foreach (var note in beat.Notes)
        {
            note.HasEffectSlur = false;
            note.IsEffectSlurOrigin = false;
            note.EffectSlurOrigin = null;
            note.EffectSlurDestination = null;
        }
    }

    /// <summary>
    /// The arc part of alphaTab's finishing: the notes set theirs (Note.Finish, which also makes the arc's labels), then the beat its own, as
    /// Beat.Finish does without the rest of its work (that would add to the beat's automations).
    /// </summary>
    private static void SetArcs(Beat beat, AlphaTab.Settings settings)
    {
        foreach (var note in beat.Notes.Where(note => ArcTarget(note) is not null).ToList())
        {
            var curve = KeptBendCurves.Of(note);
            note.Finish(settings);
            curve.PutBack();
        }

        if (!beat.Notes.Any(note => note.IsVisible && note.HasEffectSlur))
        {
            return;
        }

        if (beat.EffectSlurOrigin is { } origin)
        {
            origin.EffectSlurDestination = beat.NextBeat;
            if (origin.EffectSlurDestination is { } end)
            {
                end.EffectSlurOrigin = origin;
            }

            beat.EffectSlurOrigin = null;
            return;
        }

        beat.IsEffectSlurOrigin = true;
        beat.EffectSlurDestination = beat.NextBeat;
        if (beat.EffectSlurDestination is { } destination)
        {
            destination.EffectSlurOrigin = beat;
        }
    }
}
