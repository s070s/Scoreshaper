using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A moved chord is judged as one hand shape. When the strings it gets note by note leave it wider than a hand reaches (and it was
/// not so wide before, or a note had to leave its string), or give no place at all, other strings are searched for the moved notes.
/// </summary>
internal static class MovedChordShape
{
    /// <summary>
    /// New places for all the listed notes, or null to keep what was planned note by note (<paramref name="planned"/>, complete only when
    /// <paramref name="isPlaced"/>). Tied, bent and harmonic notes and those with a fixed string keep theirs, as the notes that are not listed do.
    /// </summary>
    public static List<NoteMove>? Find(
        Beat beat, IReadOnlyList<(Note Note, int Pitch)> targets, List<NoteMove> planned, IReadOnlyCollection<Note> leaving,
        IReadOnlyDictionary<Note, int>? fixedStrings, List<int> otherVoices, bool isPlaced)
    {
        var staff = beat.Voice.Bar.Staff;
        var others = beat.Notes.Where(note => targets.All(target => target.Note != note) && !leaving.Contains(note)).ToList();
        var otherFrets = others.Where(note => !note.IsDead).Select(note => (int)note.Fret).ToList();
        int plannedStretch = ChordSearch.StretchOf(otherFrets.Concat(planned.Select(move => move.Fret)));
        if (isPlaced && (plannedStretch <= ChordSearch.HandStretch || (KeepsEveryString(planned) && WasWide(beat, leaving))))
        {
            return null;
        }

        bool CanChangeString(Note note) =>
            fixedStrings?.ContainsKey(note) != true && !TieRelease.IsTied(note) && !note.HasBend && StaffPitch.IsPlain(note);
        var movable = targets.Where(target => CanChangeString(target.Note)).ToList();
        var held = HeldMoves(staff, targets.Where(target => !CanChangeString(target.Note)), planned, fixedStrings, isPlaced);
        if (movable.Count == 0 || held is null)
        {
            return null;
        }

        var taken = others.Select(note => (int)note.String).Concat(otherVoices).ToHashSet();
        taken.UnionWith(held.Select(move => move.String));
        var choices = movable.Select(target => StringsFor(staff, target.Note, target.Pitch)).ToList();
        var fixedFrets = otherFrets.Concat(held.Select(move => move.Fret)).ToList();
        var best = ChordSearch.Best(choices, (_, number) => taken.Add(number), (_, number) => taken.Remove(number), strings =>
        {
            var frets = movable.Select((target, index) => StaffPitch.FretFor(staff, strings[index], target.Pitch)).ToList();
            var all = fixedFrets.Concat(frets).ToList();
            int distance = movable.Select((target, index) => Math.Abs(strings[index] - (int)target.Note.String)).Sum();
            return (Stretch: ChordSearch.StretchOf(all), Highest: frets.Max(), Sum: all.Sum(), Distance: distance);
        });

        // A chord with no place so far must fit the hand; one with a place must get narrower.
        int widest = isPlaced ? plannedStretch - 1 : ChordSearch.HandStretch;
        if (best is not { } found || found.Cost.Stretch > widest)
        {
            return null;
        }

        var moved = movable.Select((target, index) =>
            new NoteMove(target.Note, target.Pitch, found.Chosen[index], StaffPitch.FretFor(staff, found.Chosen[index], target.Pitch)));
        return [.. held, .. moved];
    }

    private static bool KeepsEveryString(List<NoteMove> planned) => planned.All(move => move.String == (int)move.Note.String);

    private static bool WasWide(Beat beat, IReadOnlyCollection<Note> leaving) =>
        ChordSearch.StretchOf(beat.Notes.Where(note => !note.IsDead && !leaving.Contains(note)).Select(note => (int)note.Fret)) > ChordSearch.HandStretch;

    /// <summary>The places of the notes that keep their string; null when one of them has none there.</summary>
    private static List<NoteMove>? HeldMoves(
        Staff staff, IEnumerable<(Note Note, int Pitch)> held, List<NoteMove> planned, IReadOnlyDictionary<Note, int>? fixedStrings, bool isPlaced)
    {
        var moves = new List<NoteMove>();
        foreach (var (note, pitch) in held)
        {
            if (isPlaced)
            {
                moves.Add(planned.First(move => move.Note == note));
                continue;
            }

            int number = fixedStrings is not null && fixedStrings.TryGetValue(note, out int shared) ? shared : (int)note.String;
            int fret = StaffPitch.FretFor(staff, number, pitch);
            if (!StaffPitch.FretFits(staff, fret) || moves.Any(move => move.String == number))
            {
                return null;
            }

            moves.Add(new NoteMove(note, pitch, number, fret));
        }

        return moves;
    }

    /// <summary>The strings that can play the pitch, the note's own first.</summary>
    private static List<int> StringsFor(Staff staff, Note note, int pitch) => Enumerable.Range(1, staff.Tuning.Count)
        .Where(number =>
        {
            int fret = StaffPitch.FretFor(staff, number, pitch);
            return StaffPitch.FretFits(staff, fret) && StaffPitch.TrillFits(note, staff, fret);
        })
        .OrderBy(number => Math.Abs(number - (int)note.String))
        .ToList();
}
