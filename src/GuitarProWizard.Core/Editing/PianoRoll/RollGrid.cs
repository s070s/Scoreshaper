namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// A tuplet of the grid: <paramref name="Notes"/> places in the time of <paramref name="InTimeOf"/> of the note value (3:2 is a triplet, 5:4 a quintuplet).
/// The default value (and false) means no tuplet; true means a triplet, 3:2.
/// </summary>
public readonly record struct GridTuplet(int Notes, int InTimeOf)
{
    public static GridTuplet Triplet { get; } = new(3, 2);

    public bool IsNone => Notes <= 1 || InTimeOf <= 0;

    /// <summary>"3:2", or "none".</summary>
    public string Text => IsNone ? "none" : $"{Notes}:{InTimeOf}";

    public static implicit operator GridTuplet(bool isTriplet) => isTriplet ? Triplet : default;

    /// <summary>The written length of one place (the note value of the tuplet) for a step of <paramref name="stepTicks"/> ticks.</summary>
    public int PlaceTicksOf(double stepTicks) => IsNone ? (int)Math.Round(stepTicks) : (int)Math.Round(stepTicks * Notes / InTimeOf);

    /// <summary>The exact length of a step whose rounded length is <paramref name="stepTicks"/> (a 7:4 sixteenth step is 137.14 ticks, not 137).</summary>
    public double ExactStepTicks(int stepTicks) => IsNone ? stepTicks : (double)PlaceTicksOf(stepTicks) * InTimeOf / Notes;

    /// <summary>"" when the text is "none" or a ratio the grid takes, else the plain reason why not.</summary>
    public static string Problem(string? text)
    {
        if (string.Equals(text?.Trim(), new GridTuplet().Text, StringComparison.OrdinalIgnoreCase))
        {
            return "";
        }

        return TryRead(text, out int notes, out int inTimeOf) ? CustomTuplet.Problem(notes, inTimeOf) : CustomTuplet.RatioSentence;
    }

    /// <summary>The tuplet typed as "5:4" (spaces allowed); false when it is not two whole numbers or a ratio a Guitar Pro file keeps.</summary>
    public static bool TryParse(string? text, out GridTuplet tuplet)
    {
        tuplet = default;
        if (!TryRead(text, out int notes, out int inTimeOf) || Problem(text).Length > 0)
        {
            return false;
        }

        tuplet = new GridTuplet(notes, inTimeOf);
        return true;
    }

    private static bool TryRead(string? text, out int notes, out int inTimeOf)
    {
        notes = 0;
        inTimeOf = 0;
        var parts = (text ?? "").Split(':', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[0], out notes) && int.TryParse(parts[1], out inTimeOf);
    }
}

/// <summary>
/// One choice of the grid list: its plain-words name ("1/8 triplet", "1/16 5:4"), its length in ticks (a quarter note is 960) and its kind.
/// <see cref="ExactTicks"/> is the step before rounding to whole ticks (a 7:4 step is not a whole number of ticks).
/// </summary>
public sealed record RollGridStep(string Name, int Ticks, GridTuplet Tuplet, bool IsDotted)
{
    public bool IsTriplet => Tuplet == GridTuplet.Triplet;

    /// <summary>The written length of the note value the step is of: the step itself for a straight step, one place of a tuplet.</summary>
    public int ValueTicks => Tuplet.PlaceTicksOf(Ticks);

    public double ExactTicks => Tuplet.ExactStepTicks(Ticks);

    /// <summary>What a screen reader reads for the line of the list.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// The grid of the piano roll in one place (FR-H02 to FR-H04, FR-H15): the list of grid steps, the step that follows the zoom, and snapping a tick,
/// or a distance, to the grid. Steps are counted from the start of the bar the tick is in (for a pickup bar, which is the end of a bar, from where
/// its full bar would start), so a song's own time signatures (3/4, 6/8, 7/8)
/// need no setting of their own (BR-GL5), and a step that does not divide the bar leaves a short last step that never passes the bar line.
/// </summary>
public static class RollGrid
{
    private const int WholeTicks = 3840;

    /// <summary>The grid list in the order the roll shows it: straight steps, then triplet steps, then dotted steps.</summary>
    public static IReadOnlyList<RollGridStep> Steps { get; } =
    [
        new("1/1", WholeTicks, default, false),
        new("1/2", WholeTicks / 2, default, false),
        new("1/4", WholeTicks / 4, default, false),
        new("1/8", WholeTicks / 8, default, false),
        new("1/16", WholeTicks / 16, default, false),
        new("1/32", WholeTicks / 32, default, false),
        new("1/64", WholeTicks / 64, default, false),
        new("1/2 triplet", WholeTicks / 3, GridTuplet.Triplet, false),
        new("1/4 triplet", WholeTicks / 6, GridTuplet.Triplet, false),
        new("1/8 triplet", WholeTicks / 12, GridTuplet.Triplet, false),
        new("1/16 triplet", WholeTicks / 24, GridTuplet.Triplet, false),
        new("1/4 dotted", WholeTicks / 4 * 3 / 2, default, true),
        new("1/8 dotted", WholeTicks / 8 * 3 / 2, default, true),
        new("1/16 dotted", WholeTicks / 16 * 3 / 2, default, true),
    ];

    /// <summary>
    /// The grid step of a note value (a straight or dotted step of the list) with a tuplet: the value itself for no tuplet, else its steps are the value
    /// times InTimeOf over Notes (a 1/8 in 5:4 is 384 ticks). A tuplet is of a plain value, so a dotted value loses its dot.
    /// </summary>
    public static RollGridStep WithTuplet(RollGridStep value, GridTuplet tuplet)
    {
        if (tuplet.IsNone)
        {
            return value;
        }

        string plainName = value.Name.Replace(" dotted", "", StringComparison.Ordinal);
        var plain = Steps.First(step => step.Tuplet.IsNone && step.Name == plainName);
        var listed = Steps.FirstOrDefault(step => step.Tuplet == tuplet && step.ValueTicks == plain.Ticks);
        return listed ?? new RollGridStep($"{plain.Name} {tuplet.Text}", (int)Math.Round((double)plain.Ticks * tuplet.InTimeOf / tuplet.Notes), tuplet, false);
    }

    /// <summary>The grid step with this name: a name of the list ("1/8 triplet") or a note value with a tuplet ("1/16 5:4"); null for any other text.</summary>
    public static RollGridStep? Named(string? name)
    {
        if (Steps.FirstOrDefault(step => step.Name == name) is { } listed)
        {
            return listed;
        }

        int split = name?.LastIndexOf(' ') ?? -1;
        if (name is null || split < 0 || !GridTuplet.TryParse(name[(split + 1)..], out var tuplet))
        {
            return null;
        }

        var value = Steps.FirstOrDefault(step => step.Tuplet.IsNone && !step.IsDotted && step.Name == name[..split]);
        return value is null ? null : WithTuplet(value, tuplet);
    }

    /// <summary>
    /// The bar the grid counts in. At and behind the song end it is a bar that does not exist yet, as long as the last bar: the bars a new note there adds.
    /// A last bar without a length gives no such bars, so there the grid goes on from it.
    /// </summary>
    private static (long Start, long End, long Origin) BarAround(RollTimeMap time, long tick)
    {
        int bar = time.BarAt(tick);
        long start = time.BarStart(bar);
        long end = time.BarEnd(bar);
        if (tick < time.SongEnd)
        {
            return (start, end, time.GridOrigin(bar));
        }

        long length = end - start;
        if (length <= 0)
        {
            return (start, long.MaxValue, start);
        }

        long addedStart = time.SongEnd + ((tick - time.SongEnd) / length * length);
        return (addedStart, addedStart + length, addedStart);
    }

    /// <summary>
    /// The nearest step line of the tick's bar, never past the end of that bar and never before its start, which is a place too (a pickup bar can
    /// begin between two lines). A tick behind the song gives the
    /// song end, unless <paramref name="allowsPastEnd"/> is set (a new note that adds bars): then it is counted in the bar that would be added there.
    /// </summary>
    public static long Snap(RollTimeMap time, long tick, double stepTicks, bool allowsPastEnd = false)
    {
        if (stepTicks <= 0 || time.BarCount == 0)
        {
            return Math.Max(0, tick);
        }

        if (!allowsPastEnd && tick >= time.SongEnd)
        {
            return time.SongEnd;
        }

        var (barStart, barEnd, origin) = BarAround(time, tick);
        double steps = (tick - origin) / stepTicks;
        long snapped = origin + (long)Math.Round(Math.Round(steps, MidpointRounding.AwayFromZero) * stepTicks);
        if (origin < barStart)
        {
            snapped = NearestInPickup(tick, barStart, origin, stepTicks, snapped);
        }

        return Math.Max(0, Math.Min(snapped, barEnd));
    }

    /// <summary>The place of a pickup bar nearest to the tick: the line inside the bar, or the start of the bar.</summary>
    private static long NearestInPickup(long tick, long barStart, long origin, double stepTicks, long nearestLine)
    {
        if (nearestLine < barStart)
        {
            nearestLine = origin + (long)Math.Round(Math.Ceiling((barStart - origin) / stepTicks) * stepTicks);
        }

        return Math.Abs(tick - barStart) <= Math.Abs(tick - nearestLine) ? barStart : nearestLine;
    }

    /// <summary>The step line at or before the tick, never before the start of the tick's bar. A step line is rounded to a whole tick, so a 7:4 step still adds up to its bar.</summary>
    public static long SnapDown(RollTimeMap time, long tick, double stepTicks)
    {
        if (stepTicks <= 0 || time.BarCount == 0)
        {
            return Math.Max(0, tick);
        }

        var (barStart, _, origin) = BarAround(time, tick);
        double steps = (tick - origin) / stepTicks;
        long line = origin + (long)Math.Round(Math.Floor(steps) * stepTicks);
        return Math.Max(0, origin < barStart ? Math.Max(barStart, line) : line);
    }

    /// <summary>
    /// The step line one step after (<paramref name="direction"/> 1) or before (-1) a tick that lies on a line, counted from the bar's start, so an uneven step
    /// (7:4) never drifts and never passes a bar line of the song. A tick between two lines moves by one rounded step.
    /// </summary>
    public static long StepFrom(RollTimeMap time, long tick, double stepTicks, int direction)
    {
        var (barStart, barEnd, origin) = BarAround(time, tick);
        double position = (tick - origin) / stepTicks;
        double line = Math.Round(position);
        bool isOnLine = Math.Abs(position - line) * stepTicks <= 1;
        // The start of a pickup bar is a place even when it is not on a line.
        if (!isOnLine && tick != barStart)
        {
            return tick + (direction * (long)Math.Round(stepTicks));
        }

        bool isAtBarStart = tick == barStart || origin + (long)Math.Round(line * stepTicks) <= barStart;
        if (isAtBarStart && direction < 0 && barStart > 0)
        {
            return SnapDown(time, barStart - 1, stepTicks);
        }

        if (!isOnLine && direction < 0)
        {
            return barStart;
        }

        double target = isOnLine ? line + direction : Math.Ceiling(position);
        long next = origin + (long)Math.Round(target * stepTicks);
        if (direction > 0)
        {
            return Math.Min(next, barEnd);
        }

        return origin < barStart ? Math.Max(next, barStart) : next;
    }

    /// <summary>A distance moved, rounded to a whole number of steps (a move keeps a note's place inside the grid).</summary>
    public static long SnapDelta(long delta, double stepTicks)
    {
        if (stepTicks <= 0)
        {
            return delta;
        }

        return (long)Math.Round(Math.Round(delta / stepTicks, MidpointRounding.AwayFromZero) * stepTicks);
    }
}
