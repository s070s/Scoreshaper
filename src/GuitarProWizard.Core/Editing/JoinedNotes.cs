using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>Notes joined by a hammer-on, pull-off or slide: the join works along one string only, so a move gives them all the same string.</summary>
internal static class JoinedNotes
{
    // More than any way of the hand.
    private const int OpenStringFingerCost = 1000;

    /// <summary>The groups of joined notes that hold one of these notes; a note without a join is in none.</summary>
    public static List<List<Note>> GroupsOf(IEnumerable<Note> notes)
    {
        var groups = new List<List<Note>>();
        var seen = new HashSet<Note>();
        foreach (var start in notes.Where(note => !seen.Contains(note)))
        {
            var group = new List<Note> { start };
            seen.Add(start);
            for (int index = 0; index < group.Count; index++)
            {
                group.AddRange(PartnersOf(group[index]).Where(seen.Add).ToList());
            }

            if (group.Count > 1)
            {
                groups.Add(group);
            }
        }

        return groups;
    }

    /// <summary>
    /// The shared string for each moving note (a key of <paramref name="pitches"/>, with its new pitch) that is joined to another note. Joined notes that do not
    /// move keep their string, so the group must take that one. A group that no string holds gets none. <paramref name="isInArea"/> and
    /// <paramref name="isInRange"/> limit the frets and strings; the string whose frets are nearest to <paramref name="hand"/> wins, without a hand the own string.
    /// </summary>
    public static Dictionary<Note, int> OneStringFor(
        Dictionary<Note, int> pitches, Func<int, bool>? isInArea = null, Func<Staff, int, bool>? isInRange = null, int? hand = null)
    {
        var chosen = new Dictionary<Note, int>();
        var taken = new HashSet<(Beat Beat, int String)>();
        foreach (var group in GroupsOf(pitches.Keys))
        {
            var staff = group[0].Beat.Voice.Bar.Staff;
            var moving = group.Where(pitches.ContainsKey).ToList();
            bool IsFree(int number) => group.All(note => pitches.ContainsKey(note)
                ? (isInRange?.Invoke(staff, number) ?? true) && !taken.Contains((note.Beat, number))
                    && !note.Beat.Notes.Any(other => !pitches.ContainsKey(other) && (int)other.String == number) && Fits(note, number)
                : (int)note.String == number);
            bool Fits(Note note, int number)
            {
                int fret = StaffPitch.FretFor(staff, number, pitches[note]);
                return StaffPitch.FretFits(staff, fret) && (isInArea?.Invoke(fret) ?? true) && StaffPitch.TrillFits(note, staff, fret);
            }

            int Cost(int number) => moving.Sum(note =>
            {
                int fret = StaffPitch.FretFor(staff, number, pitches[note]);
                // A bent, shaken or slid note takes an open string only when no other string holds the group.
                int openFingerCost = fret == 0 && FingerNeed.Of(note) ? OpenStringFingerCost : 0;
                if (hand is not { } place)
                {
                    return openFingerCost + ((int)note.String == number ? 0 : 1);
                }

                return openFingerCost + (fret == 0 ? 0 : Math.Abs(fret - place));
            });

            var free = Enumerable.Range(1, staff.Tuning.Count).Where(IsFree).OrderBy(Cost).ToList();
            if (free.Count == 0)
            {
                continue;
            }

            foreach (var note in moving)
            {
                chosen[note] = free[0];
                taken.Add((note.Beat, free[0]));
            }
        }

        return chosen;
    }

    /// <summary>How many joins end on two strings with these moves; asked before the moves are written.</summary>
    public static int LostBy(IReadOnlyList<NoteMove> moves)
    {
        var newStrings = moves.ToDictionary(move => move.Note, move => move.String);
        int StringOf(Note note) => newStrings.TryGetValue(note, out int number) ? number : (int)note.String;
        return GroupsOf(newStrings.Keys).SelectMany(group => group).Sum(note =>
            new[] { note.HammerPullDestination, note.SlideTarget }.OfType<Note>().Distinct()
                .Count(next => next.String == note.String && StringOf(next) != StringOf(note)));
    }

    public static string LostSentence(int count) => count == 1
        ? "1 hammer-on, pull-off or slide was lost, as its notes are now on two strings."
        : $"{count} hammer-ons, pull-offs or slides were lost, as their notes are now on different strings.";

    private static IEnumerable<Note> PartnersOf(Note note) =>
        new[] { note.HammerPullOrigin, note.HammerPullDestination, note.SlideOrigin, note.SlideTarget }
            .OfType<Note>()
            .Where(other => other.String == note.String);
}
