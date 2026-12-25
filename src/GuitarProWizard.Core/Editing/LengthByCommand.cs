using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the amount of Shorten by and Lengthen by is counted in.</summary>
public enum LengthByUnit
{
    /// <summary>A fixed time in ticks: a note value in the score, a number of grid steps in the piano roll.</summary>
    Ticks,

    /// <summary>Milliseconds, turned into ticks at the tempo of the note's bar.</summary>
    Milliseconds,

    /// <summary>A percentage of the note's own length.</summary>
    Percent,
}

/// <summary>
/// Shorten by and Lengthen by in the score: every selected beat gets its own length less or more the amount, and is written as the valid
/// note value (a 1/64 to a 1/1 note with no dot, one dot or two dots) that is closest to the result. The time then moves as for the other
/// length commands (<see cref="SetLengthCommand"/>): a longer beat uses up the rests after it, else pushes the music on and ties at bar lines;
/// a shorter beat keeps its start and leaves rests. A beat that keeps its written length is left as it is.
/// </summary>
public sealed class LengthByCommand(IReadOnlyList<BeatPosition> positions, bool longer, LengthByUnit unit, int amount) : RhythmCommand(positions), ICarriesMarks
{
    private const int PercentBase = 100;
    private const int ShortestTicks = BeatChunker.TicksPerWhole / 64;
    private const string NothingChanges = "No selected note changes with this amount.";

    private static readonly int[] ShortestToLongestDivisors = [64, 32, 16, 8, 4, 2, 1];
    private static readonly int[] DotCounts = [0, 1, 2];

    /// <summary>Every written length a beat can have, with its ticks.</summary>
    private static readonly List<(Duration Duration, int Dots, int Ticks)> ValidLengths =
    [
        .. ShortestToLongestDivisors.SelectMany(divisor => DotCounts, (divisor, dots) => ((Duration)divisor, dots, Ticks((Duration)divisor, dots))),
    ];

    private readonly Dictionary<int, double> tempoOfBar = [];

    // One chosen place is the user correcting that note's length; several are one rule for all, which nobody has listened to.
    public bool CarriesMarks => Positions.Count > 1;

    public override string Description => longer ? "Lengthen by" : "Shorten by";

    protected override bool PushesMusic => true;

    protected override bool LeavesOutGraceBeats => true;

    /// <summary>
    /// The length in ticks after the change: the old length less or more the amount, never below a 1/64 note. <paramref name="tempo"/> (beats per
    /// minute) turns milliseconds into ticks; the other units ignore it.
    /// </summary>
    public static int TicksAfter(int oldTicks, bool longer, LengthByUnit unit, int amount, double tempo)
    {
        long change = unit switch
        {
            LengthByUnit.Milliseconds => RollOperations.MillisecondsToTicks(amount, tempo),
            LengthByUnit.Percent => (long)Math.Round((double)oldTicks * amount / PercentBase, MidpointRounding.AwayFromZero),
            _ => amount,
        };
        long target = longer ? oldTicks + change : oldTicks - change;
        return (int)Math.Max(target, ShortestTicks);
    }

    public override EditResult Apply(Score score)
    {
        tempoOfBar.Clear();
        var found = TargetBeats(score);
        if (found.Count > 0 && !found.Contains(null) && found.OfType<Beat>().All(beat => !IsChanged(beat)) && !found.All(IsGraceBeat))
        {
            return EditResult.Refused(NothingChanges);
        }

        return base.Apply(score);
    }

    protected override NewLength LengthFor(Beat beat)
    {
        int target = TicksAfter(Ticks(beat.Duration, (int)beat.Dots), longer, unit, amount, TempoFor(beat));
        var closest = ValidLengths.MinBy(candidate => (Math.Abs(candidate.Ticks - target), candidate.Dots));
        return new NewLength(closest.Duration, closest.Dots, false);
    }

    protected override void ReleaseTies(Beat beat) => ReleaseTiesOfShorterBeat(beat);

    /// <summary>The tempo at the beat's bar, read once per bar (it is found by reading the bars before); only milliseconds need it.</summary>
    private double TempoFor(Beat beat)
    {
        if (unit != LengthByUnit.Milliseconds)
        {
            return 0;
        }

        int bar = (int)beat.Voice.Bar.Index;
        if (!tempoOfBar.TryGetValue(bar, out double tempo))
        {
            tempo = RollPlayLine.TempoAt(beat.Voice.Bar.Staff.Track.Score, bar);
            tempoOfBar[bar] = tempo;
        }

        return tempo;
    }

    private bool IsChanged(Beat beat)
    {
        var length = LengthFor(beat);
        return length.Duration != beat.Duration || length.Dots != (int)beat.Dots;
    }
}
