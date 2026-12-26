using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One tuplet group of a bar, of the ratio <see cref="Notes"/> in the time of <see cref="InTimeOf"/>, made of <see cref="Places"/> places, each written
/// as <see cref="PlaceTicks"/> ticks (a plain note value) and sounding <see cref="StepTicks"/>, so the group sounds <see cref="Length"/> ticks from <see cref="Start"/>. A place start is rounded
/// from its own count, so a 7:4 group of sixteenths (137.14 ticks a place) adds up to its length.
/// </summary>
internal sealed record TupletCell(long Start, int Notes, int InTimeOf, int PlaceTicks)
{
    private const int OnPlaceTolerance = 2;

    /// <summary>As many as <see cref="Notes"/> for a group of equal notes; a half note and two eighths of 3:2 are six eighth places.</summary>
    public int Places { get; init; } = Notes;

    public int Length => InTimeOf * PlaceTicks * Places / Notes;

    public long End => Start + Length;

    public double StepTicks => (double)Length / Places;

    /// <summary>The tick where place <paramref name="place"/> (0 to <see cref="Places"/>) starts.</summary>
    public long PlaceStart(int place) => Start + (long)Math.Round(place * StepTicks, MidpointRounding.AwayFromZero);

    /// <summary>The place nearest to the tick, from 0 to <see cref="Places"/>.</summary>
    public int PlaceAt(long tick) => (int)Math.Clamp(Math.Round((tick - Start) / StepTicks, MidpointRounding.AwayFromZero), 0, Places);

    /// <summary>True when the tick is inside the group and within a couple of ticks of a place start.</summary>
    public bool IsOnPlace(long tick) => tick >= Start && tick < End && Math.Abs(tick - PlaceStart(PlaceAt(tick))) <= OnPlaceTolerance;

    /// <summary>The whole places a length of ticks covers; 0 when the length is not a whole number of places.</summary>
    public int PlacesOf(long ticks)
    {
        int places = (int)Math.Round(ticks / StepTicks, MidpointRounding.AwayFromZero);
        return places >= 1 && Math.Abs(ticks - (places * StepTicks)) <= OnPlaceTolerance ? places : 0;
    }

    /// <summary>True when a note that starts at <paramref name="start"/> and lasts <paramref name="ticks"/> sits on whole places of the group, inside it.</summary>
    public bool Holds(long start, long ticks) => IsOnPlace(start) && PlacesOf(ticks) > 0 && start + ticks <= End + OnPlaceTolerance;
}

/// <summary>Finds the tuplet groups a voice's bar is written in, so the roll can write the unchanged beats of such a bar again as they were.</summary>
internal static class TupletCells
{
    /// <summary>
    /// The group each tuplet beat is in, cut by the one rule of <see cref="TupletGroups"/>; <paramref name="broken"/> is the first beat of a group
    /// that lacks notes (null = none). The places of a cell are the largest plain value that every length of its group is a multiple of.
    /// </summary>
    public static Dictionary<Beat, TupletCell> Read(IEnumerable<(Beat Beat, long Start)> beats, out Beat? broken)
    {
        var cells = new Dictionary<Beat, TupletCell>(ReferenceEqualityComparer.Instance);
        var startOf = beats.ToDictionary(entry => entry.Beat, entry => entry.Start, (IEqualityComparer<Beat>)ReferenceEqualityComparer.Instance);
        broken = null;
        foreach (var group in TupletGroups.Of(startOf.Keys.OrderBy(beat => startOf[beat]).ThenBy(beat => beat.Index)))
        {
            var counted = group.Where(beat => beat.GraceType == GraceType.None).ToList();
            var cell = TupletGroups.IsComplete(counted) ? CellOf(counted, startOf[counted[0]]) : null;
            if (cell is null)
            {
                broken ??= counted[0];
                continue;
            }

            counted.ForEach(beat => cells[beat] = cell);
        }

        return cells;
    }

    /// <summary>Null when the lengths have no plain place value in common.</summary>
    private static TupletCell? CellOf(List<Beat> group, long start)
    {
        var lengths = group.Select(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)).ToList();
        int notes = (int)group[0].TupletNumerator;
        int inTimeOf = (int)group[0].TupletDenominator;
        int common = lengths.Aggregate(GreatestCommonDivisor);
        int place = common;
        while (place > 0 && MeterGrid.LengthOf(place) is not { Dots: 0 })
        {
            place = LargestDivisorBelow(common, place);
        }

        bool isUsable = place > 0 && notes > 1 && inTimeOf >= 1;
        return isUsable ? new TupletCell(start, notes, inTimeOf, place) { Places = lengths.Sum() / place } : null;
    }

    private static int GreatestCommonDivisor(int first, int second) => second == 0 ? first : GreatestCommonDivisor(second, first % second);

    /// <summary>The next smaller number that divides <paramref name="value"/>; 0 when there is none.</summary>
    private static int LargestDivisorBelow(int value, int below)
    {
        for (int divisor = below - 1; divisor > 0; divisor--)
        {
            if (value % divisor == 0)
            {
                return divisor;
            }
        }

        return 0;
    }
}
