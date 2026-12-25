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
/// <paramref name="songEndTick"/> is the end of the written song, where the bars a take adds are put.
/// </summary>
public sealed class RollPlayOrder(Func<double, long?> writtenTickAt, IReadOnlyList<PlayedBar> playedBars, long songEndTick)
{
    /// <summary>The step of the look back from a song time where no bar sounds (past the end of the song).</summary>
    private const double LookBackMilliseconds = 10;

    /// <summary>
    /// The written tick that sounds at the song time. Past the end of the last bar the ticks count on (<see cref="TickPastTheEnd"/>); where else no bar sounds it is
    /// the last tick that did sound. Never before the song time <paramref name="notBeforeMilliseconds"/>, where the take began.
    /// </summary>
    public long TickAt(double songMilliseconds, double notBeforeMilliseconds)
    {
        if (TickPastTheEnd(songMilliseconds) is { } counted)
        {
            return counted;
        }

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
    /// After the last played bar the ticks count on from the end of the written song at that bar's tempo: a recording goes on there until Stop, and its notes are
    /// written in added bars. The last played bar is not always the one written last (D.S. al Fine). Null before that time.
    /// </summary>
    private long? TickPastTheEnd(double songMilliseconds)
    {
        if (playedBars.Count == 0 || songMilliseconds < playedBars[^1].EndMilliseconds)
        {
            return null;
        }

        var last = playedBars[^1];
        double ticksPerMillisecond = (last.WrittenEndTick - last.WrittenStartTick) / (last.EndMilliseconds - last.StartMilliseconds);
        return songEndTick + (long)Math.Round((songMilliseconds - last.EndMilliseconds) * ticksPerMillisecond);
    }

    /// <summary>
    /// The unbroken stretches of written ticks that sound from one song time to another, in play order: a bar that follows the one before it in the written
    /// order joins it; a repeat or a jump starts a new run. A bar played from its start or to its end has the written edge of the bar there.
    /// </summary>
    public IReadOnlyList<RollPlayedRun> RunsBetween(double fromMilliseconds, double untilMilliseconds)
    {
        var runs = new List<RollPlayedRun>();
        foreach (var bar in BarsAndBeyond().Where(bar => bar.EndMilliseconds > fromMilliseconds && bar.StartMilliseconds < untilMilliseconds))
        {
            double start = Math.Max(fromMilliseconds, bar.StartMilliseconds);
            double end = Math.Min(untilMilliseconds, bar.EndMilliseconds);
            long fromTick = start <= bar.StartMilliseconds ? bar.WrittenStartTick : TickInside(bar, start, fromMilliseconds);
            long untilTick = end >= bar.EndMilliseconds ? bar.WrittenEndTick : TickInside(bar, end, fromMilliseconds);
            if (runs.Count > 0 && runs[^1].UntilTick == fromTick)
            {
                var previous = runs[^1];
                runs[^1] = previous with { EndMilliseconds = end, UntilTick = untilTick };
                continue;
            }

            runs.Add(new RollPlayedRun(start, end, fromTick, untilTick));
        }

        return runs;
    }

    /// <summary>The played bars, and one more stretch without an end behind them: after the last bar the take goes on until Stop.</summary>
    private IEnumerable<PlayedBar> BarsAndBeyond()
    {
        if (playedBars.Count == 0)
        {
            return playedBars;
        }

        var last = playedBars[^1];
        return playedBars.Append(last with
        {
            StartMilliseconds = last.EndMilliseconds,
            EndMilliseconds = double.PositiveInfinity,
            WrittenStartTick = songEndTick,
            WrittenEndTick = long.MaxValue,
        });
    }

    /// <summary>
    /// The written tick of an edge of the take inside a played bar. Half a tick before a jump the clock already answers with the place jumped to, so late in a
    /// bar an answer outside the bar, or its very start, is the end of the bar.
    /// </summary>
    private long TickInside(PlayedBar bar, double songMilliseconds, double fromMilliseconds)
    {
        long tick = TickAt(songMilliseconds, fromMilliseconds);
        bool isLateInBar = songMilliseconds > (bar.StartMilliseconds + bar.EndMilliseconds) / 2;
        bool hasJumped = isLateInBar && (tick <= bar.WrittenStartTick || tick > bar.WrittenEndTick);
        return hasJumped ? bar.WrittenEndTick : Math.Clamp(tick, bar.WrittenStartTick, bar.WrittenEndTick);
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
