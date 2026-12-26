using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The bars of the song as they were when a take started. An edit during the take may put bars in or take bars out before the take is written: the take then
/// moves with its music, and what it played in a bar that is gone goes with that bar.
/// </summary>
public sealed class RollTakeBars
{
    private readonly List<(MasterBar Bar, long Start)> atStart;

    private RollTakeBars(Score score) => atStart = [.. score.MasterBars.Select(bar => (bar, (long)bar.Start))];

    /// <summary>The bars of the track's song as they are now; null when no track is kept.</summary>
    public static RollTakeBars? Of(Track? track) => track is null ? null : new RollTakeBars(track.Score);

    /// <summary>The take at the places its bars have in <paramref name="score"/> now; the take itself when no bar has moved.</summary>
    public RollTake Move(RollTake take, Score score)
    {
        bool isUnchanged = atStart.Count <= score.MasterBars.Count
            && atStart.Select((entry, index) => ReferenceEquals(score.MasterBars[index], entry.Bar) && (long)entry.Bar.Start == entry.Start).All(same => same);
        if (isUnchanged)
        {
            return take;
        }

        var notes = take.Notes.Select(note => MovedNote(note, score)).OfType<RecordedNote>().ToList();
        var pedals = take.Pedals.Where(pedal => Moved(pedal.StartTick, score) is not null)
            .Select(pedal => pedal with { StartTick = Moved(pedal.StartTick, score)!.Value }).ToList();
        var spans = take.PlayedSpans?.Select(span => new RollTickSpan(Start(span.FromTick, score), End(span.UntilTick, score)))
            .Where(span => span.UntilTick > span.FromTick).ToList();
        return new RollTake(Start(take.StartTick, score), End(take.EndTick, score), notes, pedals, spans) { TidyReachTicks = take.TidyReachTicks };
    }

    private RecordedNote? MovedNote(RecordedNote note, Score score)
    {
        if (Moved(note.WrittenStartTick, score) is not { } written)
        {
            return null;
        }

        long shift = written - note.WrittenStartTick;
        return note with { ExactStartTick = Math.Max(0, note.ExactStartTick + shift), WrittenStartTick = written };
    }

    private int BarAt(long tick) => Math.Max(0, atStart.FindLastIndex(entry => entry.Start <= tick));

    /// <summary>Where the tick is now; null when its bar is gone.</summary>
    private long? Moved(long tick, Score score)
    {
        var (bar, start) = atStart[BarAt(tick)];
        return score.MasterBars.Contains(bar) ? (long)bar.Start + (tick - start) : null;
    }

    /// <summary>The start of the first bar behind the tick's bar that is still there; the end of the song when there is none.</summary>
    private long NextBarStart(long tick, Score score)
    {
        var next = atStart.Skip(BarAt(tick) + 1).Select(entry => entry.Bar).FirstOrDefault(score.MasterBars.Contains);
        var last = score.MasterBars[^1];
        return (long)(next?.Start ?? last.Start + last.CalculateDuration());
    }

    private long Start(long tick, Score score) => Moved(tick, score) ?? NextBarStart(tick, score);

    /// <summary>An end is not part of its stretch, so it goes with the last tick inside.</summary>
    private long End(long tick, Score score) => Moved(tick - 1, score) is { } last ? last + 1 : NextBarStart(tick - 1, score);
}
