using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The rule for moving and copying tuplet notes, for drag, keys and duplicate: a whole tuplet group moved by whole beats of the group stays that
/// group, else each of its notes goes to the grid on its own.
/// </summary>
internal static class RollTupletMoves
{
    /// <summary>Applies the rule to the notes of a change (<paramref name="changed"/>, replaced in place); <paramref name="asRead"/> are the notes before it.</summary>
    public static void Apply(List<PlacedNote> changed, IReadOnlyList<PlacedNote> asRead, RollTimeMap time, int gridStepTicks, GridTuplet tripletGrid)
    {
        var moves = Enumerable.Range(0, changed.Count)
            .Where(index => IsTupletMove(changed[index]))
            .GroupBy(index => (Cell: changed[index].Source!.Cell!, Shift: changed[index].WrittenStart - changed[index].Source!.WrittenStart))
            .ToList();
        foreach (var move in moves)
        {
            var movedCell = MovedCell(move.Key.Cell, move.Key.Shift, time);
            bool keepsGroup = movedCell is not null && HoldsWholeGroup(asRead, move.Key.Cell, move.Select(index => changed[index].Source!));
            foreach (int index in move)
            {
                if (keepsGroup)
                {
                    changed[index] = changed[index] with { Cell = movedCell };
                }
                else if (gridStepTicks > 0)
                {
                    changed[index] = OnGrid(changed[index], time, tripletGrid.ExactStepTicks(gridStepTicks));
                }
            }
        }
    }

    /// <summary>True when every note of the tuplet group of the beat is among the items.</summary>
    public static bool IsWholeGroupChosen(Beat beat, IReadOnlySet<SelectedItem> items)
    {
        var cells = TupletCells.Read(beat.Voice.Beats.Select(other => (other, (long)other.DisplayStart)), out _);
        if (!cells.TryGetValue(beat, out var cell))
        {
            return false;
        }

        return cells.Where(entry => entry.Value == cell)
            .SelectMany(entry => entry.Key.Notes)
            .Where(note => !note.IsTieDestination)
            .All(note => items.Contains(new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))));
    }

    /// <summary>A tuplet note written at another place with the same length (a resize changes the length and has its own rule).</summary>
    private static bool IsTupletMove(PlacedNote note) =>
        note.Source is { Cell: not null } source && note.WrittenStart != source.WrittenStart && note.WrittenTicks == source.WrittenTicks;

    /// <summary>The group at its new place; null when the move is no whole number of its beats or the group would cross a bar line.</summary>
    private static TupletCell? MovedCell(TupletCell cell, long shift, RollTimeMap time)
    {
        long start = cell.Start + shift;
        if (start < 0)
        {
            return null;
        }

        int bar = time.BarAt(start);
        long beatTicks = Math.Min(cell.Length, time.BeatTicks(bar));
        bool fits = shift % beatTicks == 0 && start + cell.Length <= time.BarEnd(bar);
        return fits ? cell with { Start = start } : null;
    }

    /// <summary>True when the moved notes are all the notes of the group, each written inside it.</summary>
    private static bool HoldsWholeGroup(IReadOnlyList<PlacedNote> asRead, TupletCell cell, IEnumerable<PlacedNote> moved)
    {
        var movedNotes = moved.ToHashSet();
        var members = asRead.Where(note => note.Cell == cell || (note.Pieces ?? []).Any(piece => piece.Cell == cell));
        return members.All(note => movedNotes.Contains(note) && note.Cell == cell && cell.Holds(note.WrittenStart, note.WrittenTicks));
    }

    /// <summary>The note on the nearest grid line, its length a whole number of grid steps (at least one); it keeps its own timing offset.</summary>
    private static PlacedNote OnGrid(PlacedNote note, RollTimeMap time, double stepTicks)
    {
        long writtenStart = RollGrid.Snap(time, Math.Max(0, note.WrittenStart), stepTicks, allowsPastEnd: true);
        return note with
        {
            Start = writtenStart + note.OffsetTicks,
            WrittenTicks = OnGridLength(note.WrittenTicks, stepTicks),
            SoundTicks = OnGridLength(note.SoundTicks, stepTicks),
        };
    }

    private static int OnGridLength(int ticks, double stepTicks)
    {
        double steps = Math.Max(1, Math.Round(ticks / stepTicks, MidpointRounding.AwayFromZero));
        return (int)Math.Round(steps * stepTicks, MidpointRounding.AwayFromZero);
    }
}
