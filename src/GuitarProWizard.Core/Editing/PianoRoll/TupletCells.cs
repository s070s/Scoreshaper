using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One tuplet group of a bar: <see cref="Notes"/> places in the time of <see cref="InTimeOf"/> places, each place written as <see cref="PlaceTicks"/> ticks
/// (a plain note value) and sounding <see cref="StepTicks"/>, so the group sounds <see cref="Length"/> ticks from <see cref="Start"/>. A place start is rounded
/// from its own count, so a 7:4 group of sixteenths (137.14 ticks a place) adds up to its length.
/// </summary>
internal sealed record TupletCell(long Start, int Notes, int InTimeOf, int PlaceTicks)
{
    private const int OnPlaceTolerance = 2;

    public int Length => InTimeOf * PlaceTicks;

    public long End => Start + Length;

    public double StepTicks => (double)Length / Notes;

    /// <summary>The tick where place <paramref name="place"/> (0 to <see cref="Notes"/>) starts.</summary>
    public long PlaceStart(int place) => Start + (long)Math.Round(place * StepTicks, MidpointRounding.AwayFromZero);

    /// <summary>The place nearest to the tick, from 0 to <see cref="Notes"/>.</summary>
    public int PlaceAt(long tick) => (int)Math.Clamp(Math.Round((tick - Start) / StepTicks, MidpointRounding.AwayFromZero), 0, Notes);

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
    /// The group each tuplet beat is in. A run of beats of one ratio is a group when its written lengths add up to the notes of the ratio times the shortest one
    /// (three eighths, or a quarter and an eighth, in 3:2) and are whole multiples of it; <paramref name="broken"/> is the first beat of a run that is not (null = none).
    /// </summary>
    public static Dictionary<Beat, TupletCell> Read(IEnumerable<(Beat Beat, long Start)> beats, out Beat? broken)
    {
        var cells = new Dictionary<Beat, TupletCell>(ReferenceEqualityComparer.Instance);
        var run = new List<(Beat Beat, long Start, int Written)>();
        Beat? firstBroken = null;
        foreach (var (beat, start) in beats)
        {
            if (run.Count > 0 && !(VoiceFlow.IsTuplet(beat) && SameRatio(run[0].Beat, beat)))
            {
                firstBroken ??= run[0].Beat;
                run.Clear();
            }

            if (!VoiceFlow.IsTuplet(beat))
            {
                continue;
            }

            run.Add((beat, start, RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)));
            var closed = TryClose(run);
            if (closed is not null)
            {
                run.ForEach(entry => cells[entry.Beat] = closed);
                run.Clear();
            }
            else if (IsOverfull(run))
            {
                firstBroken ??= run[0].Beat;
                run.Clear();
            }
        }

        broken = firstBroken ?? (run.Count > 0 ? run[0].Beat : null);
        return cells;
    }

    private static bool SameRatio(Beat first, Beat second) =>
        first.TupletNumerator == second.TupletNumerator && first.TupletDenominator == second.TupletDenominator;

    private static TupletCell? TryClose(List<(Beat Beat, long Start, int Written)> run)
    {
        int notes = (int)run[0].Beat.TupletNumerator;
        int inTimeOf = (int)run[0].Beat.TupletDenominator;
        int place = run.Min(entry => entry.Written);
        bool isWhole = notes > 1 && inTimeOf >= 1 && run.Sum(entry => entry.Written) == notes * place && run.All(entry => entry.Written % place == 0);
        bool isPlain = MeterGrid.LengthOf(place) is { Dots: 0 };
        return isWhole && isPlain ? new TupletCell(run[0].Start, notes, inTimeOf, place) : null;
    }

    private static bool IsOverfull(List<(Beat Beat, long Start, int Written)> run) =>
        run.Sum(entry => entry.Written) > run[0].Beat.TupletNumerator * run.Min(entry => entry.Written);
}
