using AlphaTab.Model;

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
            return RollOperationResult.Refused($"A note of {tooShort.SoundTicks} ticks cannot be cut into {parts} parts: each part would be shorter than the shortest note the roll writes (a 64th note, {ShortestPieceTicks} ticks). Choose fewer parts.");
        }

        var removals = chosen.Notes.Select(note => note.Item).ToList();
        var pieces = chosen.Notes.SelectMany(note => PiecesOf(note, EvenCutPoints(note, parts))).ToList();
        var (stepTicks, tripletGrid) = TripletPartsOf(chosen.Notes, parts);
        return RollOperationSupport.Make(model, chosen, removals, pieces, "Chop notes", stepTicks, tripletGrid);
    }

    /// <summary>
    /// 3, 6 or 12 parts of notes that are all one plain value (a whole, half, quarter... note, written as sounded) are triplet steps: the layout then writes them
    /// as a 3:2 tuplet. Anything else keeps its exact lengths and writes no tuplet (0, false).
    /// </summary>
    private static (int StepTicks, bool TripletGrid) TripletPartsOf(IReadOnlyList<RollNote> notes, int parts)
    {
        int ticks = notes[0].WrittenTicks;
        bool isPlainValue = RollGrid.Steps.Any(step => step.Ticks == ticks && !step.IsTriplet && !step.IsDotted) && notes.All(note => note.WrittenTicks == ticks && note.SoundTicks == ticks);
        bool isTripletParts = parts is 3 or 6 or 12 && ticks % parts == 0;
        return isPlainValue && isTripletParts ? (ticks / parts, true) : (0, false);
    }

    /// <summary>The note's start, the points that cut it into even parts, and its end.</summary>
    private static List<long> EvenCutPoints(RollNote note, int parts) =>
        [.. Enumerable.Range(0, parts + 1).Select(part => note.Start + ((long)note.SoundTicks * part / parts))];
}
