namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// A stretch of time on the piano roll's ruler in alphaTab ticks (a quarter note is 960): the time selection (FR-M02) and the loop (FR-M05 to FR-M07).
/// Start is where it begins and End is where it stops (that tick is not in it); the user may drag it either way round, so <see cref="Normalized"/>
/// puts the earlier tick first.
/// </summary>
public sealed record RollTimeRange(long Start, long End)
{
    /// <summary>True when the range holds no time (Start and End are the same tick).</summary>
    public bool IsEmpty => Start == End;

    /// <summary>The same range with the earlier tick as Start.</summary>
    public RollTimeRange Normalized() => Start <= End ? this : new RollTimeRange(End, Start);

    /// <summary>True when the tick is from the earlier end up to, but not including, the later end.</summary>
    public bool Contains(long tick)
    {
        var range = Normalized();
        return tick >= range.Start && tick < range.End;
    }

    /// <summary>Both ends moved to the nearest grid line (see <see cref="RollGrid.Snap"/>), earlier end first.</summary>
    public RollTimeRange Snapped(RollTimeMap time, double stepTicks)
    {
        var range = Normalized();
        return new RollTimeRange(RollGrid.Snap(time, range.Start, stepTicks), RollGrid.Snap(time, range.End, stepTicks));
    }
}
