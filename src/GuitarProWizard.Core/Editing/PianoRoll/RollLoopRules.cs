using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The loop between the two flags of the ruler (FR-M05 to FR-M07, FR-M26) and the notes a time selection takes in (FR-D07).</summary>
public static class RollLoopRules
{
    /// <summary>How many bars a new loop covers on a song that has no notes yet (FR-M25, BR-GA22: the roll shows 4 bars then).</summary>
    public const int EmptySongLoopBars = 4;

    /// <summary>
    /// The loop to use when looping is switched on (F4): the time selection exactly (FR-M26), else the loop the flags already show, else the first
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
    public static bool IsEmptySong(Score score) =>
        score.Tracks.All(track => track.Staves.All(staff => staff.Bars.All(bar => bar.Voices.All(voice => voice.Beats.All(beat => beat.Notes.Count == 0)))));

    /// <summary>The first bars of the song (fewer when the song is shorter), from the first bar's start; null for a song without bars.</summary>
    public static RollTimeRange? FirstBars(RollTimeMap time, int count) =>
        time.BarCount == 0 ? null : new RollTimeRange(time.BarStart(0), time.BarEnd(Math.Min(count, time.BarCount) - 1));

    /// <summary>The whole song, from the first bar's start to the last bar's end; null for a song without bars.</summary>
    public static RollTimeRange? WholeSong(RollTimeMap time) =>
        time.BarCount == 0 ? null : new RollTimeRange(time.BarStart(0), time.SongEnd);

    /// <summary>"Loop bar N": exactly that bar. Null when there is no such bar.</summary>
    public static RollTimeRange? Bar(RollTimeMap time, int bar) =>
        bar < 0 || bar >= time.BarCount ? null : new RollTimeRange(time.BarStart(bar), time.BarEnd(bar));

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

    /// <summary>The notes of the edited voice that start inside the time selection (FR-D07); faint notes of other voices are left out.</summary>
    public static IReadOnlyList<SelectedItem> NotesIn(RollModel model, RollTimeRange selection)
    {
        var range = selection.Normalized();
        return [.. model.NotesIn(range.Start, range.End, 0, RollViewport.MaxPitch)
            .Where(note => !note.IsFaint && range.Contains(note.Start))
            .Select(note => note.Item)];
    }
}
