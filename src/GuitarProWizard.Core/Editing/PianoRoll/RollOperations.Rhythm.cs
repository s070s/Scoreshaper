using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The rhythm tools of the roll that cut notes: Chop notes (FR-H11).</summary>
public static partial class RollOperations
{
    /// <summary>The fewest and most parts Chop notes cuts a note into.</summary>
    public const int FewestChopParts = 2;
    public const int MostChopParts = 256;

    /// <summary>The shortest piece Chop notes writes: a 64th note, the shortest note value the roll writes (its layout grid).</summary>
    private const int ShortestPieceTicks = LayoutPlanner.GridTicks;

    /// <summary>
    /// Chop notes (FR-H11): each selected note is sliced into <paramref name="parts"/> even parts that together last as long as it did (a chord is cut whole,
    /// each note on its own). The parts are new attacks. A length that does not divide evenly gives parts that differ by one tick, written as the notes that
    /// add up to them (D-odd). Refused when a part would be shorter than the shortest written value (a 64th note).
    /// </summary>
    public static RollOperationResult Chop(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int parts)
    {
        if (parts < FewestChopParts || parts > MostChopParts)
        {
            return RollOperationResult.Refused($"Chop into {FewestChopParts} to {MostChopParts} parts.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var tooShort = chosen.Notes.FirstOrDefault(note => note.SoundTicks / parts < ShortestPieceTicks);
        if (tooShort is not null)
        {
            return RollOperationResult.Refused($"A note this short cannot be cut into {parts} parts: each part would be shorter than the shortest note the piano roll writes (a 1/64 note). Choose fewer parts.");
        }

        var cut = chosen.Notes.Select(note => (Note: note, Points: EvenCutPoints(note, parts))).Where(entry => entry.Points.Count > 2).ToList();
        if (cut.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to chop. No cut falls inside a selected note.");
        }

        var removals = cut.Select(entry => entry.Note.Item).ToList();
        var pieces = cut.SelectMany(entry => PiecesOf(entry.Note, entry.Points)).ToList();
        var (stepTicks, tripletGrid) = TripletPartsOf(chosen.Notes, parts);
        var result = RollOperationSupport.Make(model, chosen, removals, pieces, "Chop notes", stepTicks, tripletGrid);
        result.Command!.AskedCells = [.. cut.SelectMany(entry => TripletCellsOf(entry.Note, parts))];
        return result;
    }

    /// <summary>
    /// The 3:2 groups of one note cut into 3, 6 or 12 parts, counted from its own start: one, two or four groups. Only a note that is one plain value
    /// without a dot and is written as long as it sounds has them; any other note keeps its exact lengths.
    /// </summary>
    private static IEnumerable<TupletCell> TripletCellsOf(RollNote note, int parts)
    {
        bool isPlainValue = IsPlainValue(note.WrittenTicks) && note.SoundTicks == note.WrittenTicks;
        if (!isPlainValue || parts is not (3 or 6 or 12) || note.WrittenTicks % parts != 0)
        {
            return [];
        }

        var triplet = GridTuplet.Triplet;
        int placeTicks = triplet.PlaceTicksOf(note.WrittenTicks / parts);
        if (MeterGrid.LengthOf(placeTicks) is not { Dots: 0 })
        {
            return [];
        }

        int cellLength = triplet.InTimeOf * placeTicks;
        return Enumerable.Range(0, parts / triplet.Notes).Select(group => new TupletCell(note.WrittenStart + (group * cellLength), triplet.Notes, triplet.InTimeOf, placeTicks));
    }

    private static bool IsPlainValue(int ticks) => RollGrid.Steps.Any(step => step.Ticks == ticks && step.Tuplet.IsNone && !step.IsDotted);

    /// <summary>
    /// 3, 6 or 12 parts of notes that are all one plain value (a whole, half, quarter... note, written as sounded) are triplet steps: the layout then writes them
    /// as a 3:2 tuplet. Anything else keeps its exact lengths and writes no tuplet (0, false).
    /// </summary>
    private static (int StepTicks, GridTuplet TripletGrid) TripletPartsOf(IReadOnlyList<RollNote> notes, int parts)
    {
        int ticks = notes[0].WrittenTicks;
        bool isPlainValue = IsPlainValue(ticks) && notes.All(note => note.WrittenTicks == ticks && note.SoundTicks == ticks);
        bool isTripletParts = parts is 3 or 6 or 12 && ticks % parts == 0;
        return isPlainValue && isTripletParts ? (ticks / parts, GridTuplet.Triplet) : (0, default);
    }

    /// <summary>
    /// The note's start, the points that cut it into even parts, and its end. The parts are counted from the written start, so a note that sounds a
    /// little early or late is cut into plain values; of a note that sounds longer than it is written, the written length is cut.
    /// </summary>
    private static List<long> EvenCutPoints(RollNote note, int parts)
    {
        long length = Math.Min(note.SoundTicks, note.WrittenTicks);
        var cuts = Enumerable.Range(1, parts - 1).Select(part => note.WrittenStart + (length * part / parts)).Where(tick => CutCounts(note, tick));
        return [note.Start, .. cuts, note.Start + note.SoundTicks];
    }
}
