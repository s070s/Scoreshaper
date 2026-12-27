namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A stretch of time in which two notes of one pitch sound at once, so one bar of the roll hides the other.</summary>
public sealed record RollOverlap(RollNote First, RollNote Second, long FromTick, long ToTick);

/// <summary>Finds the notes of the edited voice that lie on top of each other (BR-GL14). Notes that only touch do not, and grace notes take no place.</summary>
public static class RollOverlaps
{
    /// <summary>What the status line adds while the pointer is on such a note.</summary>
    public const string Sentence = "two notes here";

    // A tick of room: the ends of triplet notes are rounded.
    private const long RoundingTicks = 1;

    public static List<RollOverlap> Among(IEnumerable<RollNote> notes)
    {
        var overlaps = new List<RollOverlap>();
        foreach (var samePitch in notes.Where(TakesAPlace).GroupBy(note => note.Pitch))
        {
            AddOverlaps(overlaps, samePitch.OrderBy(note => note.Start).ToList());
        }

        return overlaps;
    }

    /// <summary>True when a note of the pitch that sounds at the tick lies on top of another one, somewhere along its length.</summary>
    public static bool IsAt(RollModel model, long tick, int pitch)
    {
        var under = model.NotesIn(tick, tick + 1, pitch, pitch).Where(note => TakesAPlace(note) && note.Start <= tick && tick < EndOf(note)).ToList();
        if (under.Count == 0)
        {
            return false;
        }

        var near = model.NotesIn(under.Min(note => note.Start), under.Max(EndOf), pitch, pitch);
        return Among(near).Any(overlap => under.Contains(overlap.First) || under.Contains(overlap.Second));
    }

    private static bool TakesAPlace(RollNote note) => !note.IsFaint && !note.IsGrace;

    private static long EndOf(RollNote note) => note.Start + note.SoundTicks;

    private static void AddOverlaps(List<RollOverlap> overlaps, List<RollNote> inTimeOrder)
    {
        for (int index = 0; index < inTimeOrder.Count; index++)
        {
            var first = inTimeOrder[index];
            long end = EndOf(first);
            foreach (var second in inTimeOrder.Skip(index + 1).TakeWhile(later => later.Start < end - RoundingTicks))
            {
                overlaps.Add(new RollOverlap(first, second, second.Start, Math.Min(end, EndOf(second))));
            }
        }
    }
}
