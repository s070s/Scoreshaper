using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The hammer-ons, pull-offs and slides a change is about to part, because one of the two notes goes and the other does not. Their marks come off
/// before the change (<see cref="LooseJoins.Cut"/>), so finishing the bars cannot join them to a later note on the string; a first note can stand bars
/// before the changed ones. <see cref="Restore"/> puts them back for Undo.
/// </summary>
internal sealed class PartedJoins
{
    private sealed record Join(Note From, bool IsHammerPull, Note? HammerPullDestination, SlideOutType Slide, Note? SlideTarget);

    private readonly List<Join> joins = [];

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

    public void Restore()
    {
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
            parted.joins.Add(new Join(from, from.IsHammerPullOrigin, from.HammerPullDestination, from.SlideOutType, from.SlideTarget));
            parted.Count += LooseJoins.Cut(from);
        }

        return parted;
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
