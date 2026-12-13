using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>A stretch of written ticks (from the first tick up to, not including, the second) that a take played.</summary>
public readonly record struct RollTickSpan(long FromTick, long UntilTick);

/// <summary>One unbroken stretch of the take in the order the song plays: the song time it lasted and the written ticks it covered.</summary>
public readonly record struct RollPlayedRun(double StartMilliseconds, double EndMilliseconds, long FromTick, long UntilTick);

/// <summary>
/// How the song plays its bars, for recording: a song with repeats, alternate endings or jumps plays bars in another order than written, so the song time a key
/// is pressed at (as the play line sees it) says which written bar was sounding. It uses the same two sources as the roll's play line: the map from song
/// time to written tick (<see cref="EditorPlayback.WrittenTickAt"/>) and the bars in play order (<see cref="EditorPlayback.PlayedBars"/>).
/// </summary>
public sealed class RollPlayOrder(Func<double, long?> writtenTickAt, IReadOnlyList<PlayedBar> playedBars)
{
    /// <summary>The step of the look back from a song time where no bar sounds (past the end of the song).</summary>
    private const double LookBackMilliseconds = 10;

    /// <summary>The time taken off the end of a bar to ask for its last tick: the bar's end time itself belongs to the next bar.</summary>
    private const double JustBeforeBarEndMilliseconds = 0.5;

    /// <summary>The written ticks two neighbouring runs may be apart and still be one run (the rounding of the tick found just before a bar end).</summary>
    private const long JoinToleranceTicks = 2;

    /// <summary>
    /// The written tick that sounds at the song time. Past the end of the song (where the play line shows nothing) it is the last tick that did sound, so a key held
    /// to the end of the song ends there. Never before the song time <paramref name="notBeforeMilliseconds"/>, where the take began.
    /// </summary>
    public long TickAt(double songMilliseconds, double notBeforeMilliseconds)
    {
        for (double probe = songMilliseconds; probe > notBeforeMilliseconds; probe -= LookBackMilliseconds)
        {
            if (writtenTickAt(probe) is { } tick)
            {
                return tick;
            }
        }

        return writtenTickAt(notBeforeMilliseconds) ?? 0;
    }

    /// <summary>
    /// The unbroken stretches of written ticks that sound from one song time to another, in play order: a bar that follows the one before it in the written
    /// order joins it; a repeat or a jump starts a new run. The last run of a bar that is played whole ends where that bar ends.
    /// </summary>
    public IReadOnlyList<RollPlayedRun> RunsBetween(double fromMilliseconds, double untilMilliseconds)
    {
        var runs = new List<RollPlayedRun>();
        foreach (var bar in playedBars.Where(bar => bar.EndMilliseconds > fromMilliseconds && bar.StartMilliseconds < untilMilliseconds))
        {
            double start = Math.Max(fromMilliseconds, bar.StartMilliseconds);
            double end = Math.Min(untilMilliseconds, bar.EndMilliseconds);
            long fromTick = TickAt(start, fromMilliseconds);
            bool playsToBarEnd = end >= bar.EndMilliseconds;

            // The tick found just before the end of a bar is its last tick, so the run ends one tick after it.
            long untilTick = playsToBarEnd ? TickAt(end - JustBeforeBarEndMilliseconds, fromMilliseconds) + 1 : TickAt(end, fromMilliseconds);
            if (runs.Count > 0 && Math.Abs(runs[^1].UntilTick - fromTick) <= JoinToleranceTicks && runs[^1].FromTick <= fromTick)
            {
                var previous = runs[^1];
                runs[^1] = previous with { EndMilliseconds = end, UntilTick = untilTick };
                continue;
            }

            runs.Add(new RollPlayedRun(start, end, fromTick, untilTick));
        }

        return runs;
    }

    /// <summary>The runs as written stretches, without overlaps: a bar played twice is one stretch.</summary>
    public static IReadOnlyList<RollTickSpan> SpansOf(IEnumerable<RollPlayedRun> runs)
    {
        var spans = new List<RollTickSpan>();
        foreach (var run in runs.Where(run => run.UntilTick > run.FromTick).OrderBy(run => run.FromTick))
        {
            if (spans.Count > 0 && run.FromTick <= spans[^1].UntilTick)
            {
                spans[^1] = spans[^1] with { UntilTick = Math.Max(spans[^1].UntilTick, run.UntilTick) };
                continue;
            }

            spans.Add(new RollTickSpan(run.FromTick, run.UntilTick));
        }

        return spans;
    }
}
