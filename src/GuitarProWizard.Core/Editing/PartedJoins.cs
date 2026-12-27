using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The hammer-ons, pull-offs and slides a change is about to part, because one of the two notes goes and the other does not. Their marks come off
/// before the change (<see cref="LooseJoins.Cut"/>), so finishing the bars cannot join them to a later note on the string; a first note can stand bars
/// before the changed ones. Where whole bars go out or come in, the marks over that edge are judged after the change (<see cref="OverTheEdge"/>).
/// <see cref="Restore"/> puts them back for Undo.
/// </summary>
internal sealed class PartedJoins
{
    private sealed record Join(Note From, bool IsHammerPull, Note? HammerPullDestination, SlideOutType Slide, Note? SlideTarget);

    private readonly List<Join> joins = [];

    /// <summary>The notes a mark leads to now, with the links back they had before.</summary>
    private readonly List<(Note To, Note? HammerPullOrigin, Note? SlideOrigin)> relinked = [];

    private PartedJoins()
    {
    }

    /// <summary>How many marks were taken off.</summary>
    public int Count { get; private set; }

    /// <summary>The bars of the notes that lost a mark.</summary>
    public IReadOnlyList<Bar> Bars => [.. joins.Select(join => join.From.Beat.Voice.Bar).Distinct()];

    /// <summary>Before notes are taken out: the marks of the notes that stay and lead to one of them.</summary>
    public static PartedJoins ByRemoving(IReadOnlyList<Note> removed)
    {
        var taken = removed.ToHashSet();
        return Cut(removed, (from, to) => !taken.Contains(from) && taken.Contains(to));
    }

    /// <summary>Before notes go to another voice: the marks of the pairs of which only one note goes.</summary>
    public static PartedJoins ByMoving(IReadOnlyCollection<Note> moved)
    {
        var going = moved.ToHashSet();
        return Cut(going, (from, to) => going.Contains(from) != going.Contains(to));
    }

    /// <summary>
    /// Before bars go out or come in behind <paramref name="lastBars"/>: the marks of these bars that lead over that edge, with the note each leads
    /// to. <see cref="JudgeOverTheEdge"/> keeps each or takes it off once the bars stand as they will.
    /// </summary>
    public static PartedJoins OverTheEdge(IEnumerable<Bar> lastBars)
    {
        var parted = new PartedJoins();
        var notes = lastBars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        parted.joins.AddRange(notes.Where(from => LooseJoins.TargetOf(from) is { } to && to.Beat.Voice.Bar.Index > from.Beat.Voice.Bar.Index).Select(JoinOf));
        return parted;
    }

    /// <summary>A mark stays when the first beat of the next bar has the same fret on that string, and leads to that note now.</summary>
    public void JudgeOverTheEdge()
    {
        foreach (var join in joins)
        {
            var from = join.From;
            // alphaTab may have dropped the mark while the new bars were empty.
            from.IsHammerPullOrigin = join.IsHammerPull;
            from.SlideOutType = join.Slide;
            KeepOrCut(join, from);
        }
    }

    /// <summary>
    /// After <see cref="JudgeOverTheEdge"/>, when the bars went in again several times behind themselves: each copy but the last has a copy behind it and is
    /// judged the same way; the last has the old music behind it and keeps its mark.
    /// </summary>
    public void JudgeInCopies(int barsPerCopy, int copies)
    {
        foreach (var join in joins)
        {
            for (int copy = 1; copy <= copies; copy++)
            {
                var from = NoteBarsLater(join.From, copy * barsPerCopy);
                if (from is null)
                {
                    continue;
                }

                from.IsHammerPullOrigin = join.IsHammerPull;
                from.SlideOutType = join.Slide;
                if (copy < copies)
                {
                    KeepOrCut(join, from);
                }
            }
        }
    }

    private void KeepOrCut(Join join, Note from)
    {
        var found = SameNoteOnTheNextBeat(join, from);
        if (found is null)
        {
            Count += LooseJoins.Cut(from);
            return;
        }

        LeadTo(from, found);
    }

    /// <summary>The note at the same place as this one, so many bars later.</summary>
    private static Note? NoteBarsLater(Note note, int bars)
    {
        var beat = note.Beat;
        var voice = beat.Voice;
        var bar = voice.Bar.Staff.Bars.ElementAtOrDefault((int)voice.Bar.Index + bars);
        var beatThere = bar?.Voices.ElementAtOrDefault((int)voice.Index)?.Beats.ElementAtOrDefault((int)beat.Index);
        return beatThere?.Notes.ElementAtOrDefault((int)note.Index);
    }

    public void Restore()
    {
        // First: a note that was also the old second note of a mark gets that link from the loop below.
        foreach (var (to, hammerPullOrigin, slideOrigin) in relinked)
        {
            to.HammerPullOrigin = hammerPullOrigin;
            to.SlideOrigin = slideOrigin;
        }

        foreach (var join in joins)
        {
            join.From.IsHammerPullOrigin = join.IsHammerPull;
            join.From.HammerPullDestination = join.HammerPullDestination;
            join.From.SlideOutType = join.Slide;
            join.From.SlideTarget = join.SlideTarget;
            if (join.HammerPullDestination is not null)
            {
                join.HammerPullDestination.HammerPullOrigin = join.From;
            }

            if (join.SlideTarget is not null)
            {
                join.SlideTarget.SlideOrigin = join.From;
            }
        }
    }

    private static PartedJoins Cut(IEnumerable<Note> going, Func<Note, Note, bool> isParted)
    {
        var parted = new PartedJoins();
        var firstNotes = going.SelectMany(Around).Distinct()
            .Where(from => LooseJoins.TargetOf(from) is { } to && isParted(from, to))
            .ToList();
        foreach (var from in firstNotes)
        {
            parted.joins.Add(JoinOf(from));
            parted.Count += LooseJoins.Cut(from);
        }

        return parted;
    }

    private static Join JoinOf(Note from) => new(from, from.IsHammerPullOrigin, from.HammerPullDestination, from.SlideOutType, from.SlideTarget);

    private static Note? SameNoteOnTheNextBeat(Join join, Note from)
    {
        var target = join.IsHammerPull ? join.HammerPullDestination : join.SlideTarget;
        var voice = from.Beat.Voice;
        var next = voice.Bar.NextBar?.Voices.ElementAtOrDefault((int)voice.Index)?.Beats.FirstOrDefault();
        return next?.Notes.FirstOrDefault(note => note.String == target?.String && note.Fret == target.Fret);
    }

    private void LeadTo(Note from, Note to)
    {
        relinked.Add((to, to.HammerPullOrigin, to.SlideOrigin));
        if (from.IsHammerPullOrigin)
        {
            from.HammerPullDestination = to;
            to.HammerPullOrigin = from;
        }

        if (from.SlideOutType is SlideOutType.Shift or SlideOutType.Legato)
        {
            from.SlideTarget = to;
            to.SlideOrigin = from;
        }
    }

    /// <summary>The note itself and the notes whose hammer-on, pull-off or slide leads to it.</summary>
    private static IEnumerable<Note> Around(Note note)
    {
        yield return note;
        if (note.HammerPullOrigin is { } hammered && LooseJoins.TargetOf(hammered) == note)
        {
            yield return hammered;
        }

        if (note.SlideOrigin is { } slid && LooseJoins.TargetOf(slid) == note)
        {
            yield return slid;
        }
    }
}
