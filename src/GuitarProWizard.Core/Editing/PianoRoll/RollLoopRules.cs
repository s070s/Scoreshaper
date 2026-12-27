using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The loop between the two flags of the ruler (FR-M05 to FR-M07, FR-M26) and the notes a time selection takes in (FR-D07).</summary>
public static class RollLoopRules
{
    /// <summary>How many bars a new loop covers on a song that has no notes yet (FR-M25, BR-GA22: the roll shows 4 bars then).</summary>
    public const int EmptySongLoopBars = 4;

    /// <summary>
    /// The loop to use when looping is switched on (F9): the time selection exactly (FR-M26), else the loop the flags already show, else the first
    /// <see cref="EmptySongLoopBars"/> bars of a song without notes (FR-M25), else the whole song. Null for a song without bars.
    /// </summary>
    public static RollTimeRange? WhenSwitchedOn(RollTimeRange? selection, RollTimeRange? current, RollTimeMap time, bool songIsEmpty = false)
    {
        if (selection is { IsEmpty: false })
        {
            return selection.Normalized();
        }

        if (current is not null)
        {
            return current;
        }

        return songIsEmpty ? FirstBars(time, EmptySongLoopBars) : WholeSong(time);
    }

    /// <summary>True when no track of the song has a note (rests only), so a loop has nothing to follow yet.</summary>
    public static bool IsEmptySong(Score score) => !score.Tracks.Any(HasNotes);

    /// <summary>True when the track has a note somewhere.</summary>
    public static bool HasNotes(Track track) =>
        track.Staves.Any(staff => staff.Bars.Any(bar => bar.Voices.Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0))));

    /// <summary>The first bars of the song (fewer when the song is shorter), from the first bar's start; null for a song without bars.</summary>
    public static RollTimeRange? FirstBars(RollTimeMap time, int count) =>
        time.BarCount == 0 ? null : new RollTimeRange(time.BarStart(0), time.BarEnd(Math.Min(count, time.BarCount) - 1));

    /// <summary>The whole song, from the first bar's start to the last bar's end; null for a song without bars.</summary>
    public static RollTimeRange? WholeSong(RollTimeMap time) =>
        time.BarCount == 0 ? null : new RollTimeRange(time.BarStart(0), time.SongEnd);

    /// <summary>"Loop bar N": exactly that bar. Null when there is no such bar.</summary>
    public static RollTimeRange? Bar(RollTimeMap time, int bar) =>
        bar < 0 || bar >= time.BarCount ? null : new RollTimeRange(time.BarStart(bar), time.BarEnd(bar));

    /// <summary>"Loop these bars": from the start of the first bar to the end of the last (counted from 0). Null when a bar is not in the song or the last is before the first.</summary>
    public static RollTimeRange? Bars(RollTimeMap time, int firstBar, int lastBar) =>
        firstBar < 0 || lastBar < firstBar || lastBar >= time.BarCount ? null : new RollTimeRange(time.BarStart(firstBar), time.BarEnd(lastBar));

    /// <summary>The first and the last bar (counted from 0) a loop touches: the last tick inside it belongs to the last bar, as the end of a loop on a bar line does.</summary>
    public static (int First, int Last) BarsOf(RollTimeRange loop, RollTimeMap time)
    {
        var range = loop.Normalized();
        return (time.BarAt(range.Start), time.BarAt(Math.Max(range.Start, range.End - 1)));
    }

    /// <summary>"Loop to the end": from the start of the bar that holds the tick to the end of the song.</summary>
    public static RollTimeRange? ToEnd(RollTimeMap time, long tick) =>
        time.BarCount == 0 ? null : new RollTimeRange(time.BarStart(time.BarAt(tick)), time.SongEnd);

    /// <summary>The loop kept inside the song: a loop that no longer has any time in the song (bars were deleted) is dropped.</summary>
    public static RollTimeRange? KeptInside(RollTimeRange? loop, RollTimeMap time)
    {
        if (loop is null || time.BarCount == 0)
        {
            return null;
        }

        var range = loop.Normalized();
        long end = Math.Min(range.End, time.SongEnd);
        return range.Start < end ? new RollTimeRange(range.Start, end) : null;
    }

    /// <summary>
    /// Where a note counts for a stretch of time: the later of its written start and its sounding start. A note that sounds a little early counts from
    /// its written place; a late or swung one from where it is seen and heard. So each note belongs to exactly one of two stretches side by side.
    /// </summary>
    internal static long PlaceOf(RollNote note) => Math.Max(note.WrittenStart, note.Start);

    /// <summary>
    /// The time selection after "starts here" or "ends here" on a beat: the other end stays while it is on the far side of the beat, else the
    /// stretch is the beat alone. The end takes the beat in.
    /// </summary>
    public static RollTimeRange WithEnd(RollTimeRange? now, RollTimeRange beat, bool isStart)
    {
        var range = now?.Normalized();
        if (isStart)
        {
            return range is not null && range.End > beat.Start ? new RollTimeRange(beat.Start, range.End) : beat;
        }

        return range is not null && range.Start < beat.End ? new RollTimeRange(range.Start, beat.End) : beat;
    }

    /// <summary>The notes of the edited voice that start inside the time selection (FR-D07); faint notes of other voices are left out.</summary>
    public static IReadOnlyList<SelectedItem> NotesIn(RollModel model, RollTimeRange selection)
    {
        var range = selection.Normalized();
        var time = model.Time;
        if (time.BarCount == 0)
        {
            return [];
        }

        // NotesIn finds notes by their sound, and a short early hit can be over before the stretch begins: look a bar further on each side.
        long from = range.Start - BarLengthAt(time, range.Start);
        long to = range.End + BarLengthAt(time, range.End);
        return [.. model.NotesIn(from, to, 0, RollViewport.MaxPitch)
            .Where(note => !note.IsFaint && range.Contains(PlaceOf(note)))
            .Select(note => note.Item)];
    }

    private static long BarLengthAt(RollTimeMap time, long tick)
    {
        int bar = time.BarAt(tick);
        return time.BarEnd(bar) - time.BarStart(bar);
    }
}
