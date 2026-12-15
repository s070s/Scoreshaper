using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Playback;

/// <summary>Bars the musician marked to practise, both ends included, counted from 1 like the strip's "Bar N".</summary>
public sealed record BarRange(int FirstBar, int LastBar);

/// <summary>
/// A drag over the strip that marks bars: the band shows while the mouse moves (<see cref="Shown"/>), but the marked bars, and so the practice loop and its restarts,
/// change once, when the drag ends (<see cref="Finish"/>).
/// </summary>
public sealed class BarMarkDrag
{
    /// <summary>The bars the drag has reached so far, null when no drag is on.</summary>
    public BarRange? Shown { get; private set; }

    public void Move(BarRange range) => Shown = range;

    /// <summary>Ends the drag: the bars it reached, or null when it never moved.</summary>
    public BarRange? Finish()
    {
        var reached = Shown;
        Shown = null;
        return reached;
    }
}

/// <summary>Where a mark is on the strip: the x positions of its left and right edge.</summary>
public readonly record struct BandEdges(double Left, double Right);

/// <summary>The marked bars: a drag sets them from one bar to another, Shift+arrow keys move the end one bar at a time.</summary>
public sealed class BarMarker
{
    private int? anchorBar;
    private int? activeBar;

    /// <summary>The marked bars, smaller bar first; null while nothing is marked.</summary>
    public BarRange? Range => anchorBar == null || activeBar == null
        ? null
        : new BarRange(Math.Min(anchorBar.Value, activeBar.Value), Math.Max(anchorBar.Value, activeBar.Value));

    public void Set(int fromBar, int toBar)
    {
        anchorBar = fromBar;
        activeBar = toBar;
    }

    public void Clear()
    {
        anchorBar = null;
        activeBar = null;
    }

    /// <summary>
    /// A Shift+arrow key: the first one marks the bar at the play position together with its neighbour in that direction;
    /// the next ones move the far end one bar further (back towards the start bar and past it, if the key says so).
    /// </summary>
    public BarRange Extend(int direction, int positionBar, int barCount)
    {
        if (anchorBar == null || activeBar == null)
        {
            anchorBar = positionBar;
            activeBar = positionBar;
        }

        activeBar = Math.Clamp(activeBar.Value + Math.Sign(direction), 1, Math.Max(1, barCount));
        return Range!;
    }
}

/// <summary>Plain place calculations for the strip: a mouse x position to a bar, a bar range to the edges of its band.</summary>
public static class StripBars
{
    /// <summary>The bar under an x position of a strip that is width wide (the whole part runs over the whole width).</summary>
    public static int BarAtX(NotePreview preview, double x, double width)
    {
        double fraction = width > 0 ? Math.Clamp(x / width, 0, 1) : 0;
        return preview.BarBeatAt(fraction * preview.DurationSeconds).Bar;
    }

    public static BandEdges EdgesOf(NotePreview preview, BarRange range, double width)
    {
        double duration = preview.DurationSeconds;
        if (duration <= 0)
        {
            return new BandEdges(0, 0);
        }

        return new BandEdges(
            preview.BarStartSeconds(range.FirstBar) / duration * width,
            preview.BarEndSeconds(range.LastBar) / duration * width);
    }
}

/// <summary>Moves between the strip's seconds (the part at full speed) and the practice file's time (slower, and a count-in bar in front).</summary>
public sealed record PracticeTimeMap(int SpeedPercent, TimeSpan CountInLength)
{
    private const double FullSpeed = PracticeSpeeds.FullSpeed;

    /// <summary>The place in the practice file of a place of the strip; the very start stays at 0 so a count-in is heard.</summary>
    public TimeSpan ToPractice(double stripSeconds) =>
        stripSeconds <= 0 ? TimeSpan.Zero : CountInLength + TimeSpan.FromSeconds(stripSeconds * FullSpeed / SpeedPercent);

    /// <summary>The place on the strip of a place of the practice file; the count-in is still at the start.</summary>
    public double ToStripSeconds(TimeSpan practicePosition) =>
        practicePosition <= CountInLength ? 0 : (practicePosition - CountInLength).TotalSeconds * SpeedPercent / FullSpeed;
}

/// <summary>Tells when a loop has to go back to its start.</summary>
public static class PracticeLoopCheck
{
    /// <summary>
    /// True once the position is within the lead of the loop's end (or past it). Windows' player needs a moment to open
    /// the file again at the start, so going back a little early keeps the beat of the loop steady.
    /// </summary>
    public static bool IsDue(TimeSpan position, TimeSpan loopEnd, TimeSpan lead) => position >= loopEnd - lead;

    /// <summary>
    /// True when the sound has to start at 0 for the count-in's clicks and then jump to the loop's start: a count-in is on
    /// and the loop begins after bar 1 (a loop from bar 1 simply starts at 0, where the clicks already are).
    /// </summary>
    public static bool ClicksThenJumpToLoop(TimeSpan countInLength, int? loopFirstBar) =>
        countInLength > TimeSpan.Zero && loopFirstBar > 1;
}
