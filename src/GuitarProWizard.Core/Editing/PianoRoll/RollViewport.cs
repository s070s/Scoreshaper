namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// What part of the song the piano roll shows and how it is zoomed. All values are in device-independent pixels (DIPs) and ticks
/// (a quarter note is 960); the painter multiplies by <see cref="Scale"/> for device pixels. Plain math, no WPF types.
/// The roll area is: the ruler on top, the key column on the left, the note grid in the middle, the lane panel at the bottom.
/// A pitch row covers the pitch values (pitch - 1, pitch]; <see cref="TopPitch"/> is the value at the top edge of the grid.
/// </summary>
public sealed class RollViewport
{
    public const double KeyColumnWidth = 48;
    public const double RulerHeight = 24;
    public const double MinRowHeight = 6;
    public const double MaxRowHeight = 60;
    public const int MaxPitch = 127;

    private const int TicksPerBeat = 960;
    private const double SmallestBeatWidth = 0.5;
    private const int BarsOfRoomAfterSong = 2;
    private const int EmptySongBars = 4;
    private const int MiddleC = 60;
    private const double TinyAmount = 1e-9;

    private double width;
    private double height;
    private double laneHeight;
    private double beatWidth = 60;
    private double rowHeight = 14;
    private long scrollTick;
    private double topPitch = MaxPitch;
    private RollTimeMap time = RollTimeMap.From(new AlphaTab.Model.Score());

    /// <summary>The whole roll area, key column and ruler included.</summary>
    public double Width
    {
        get => width;
        set
        {
            width = Math.Max(0, value);
            ClampAll();
        }
    }

    public double Height
    {
        get => height;
        set
        {
            height = Math.Max(0, value);
            ClampAll();
        }
    }

    /// <summary>The display scale (device pixels per DIP), kept for the painter.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>The height of the lane panel at the bottom; 0 when no lane is shown.</summary>
    public double LaneHeight
    {
        get => laneHeight;
        set
        {
            laneHeight = Math.Max(0, value);
            ClampAll();
        }
    }

    /// <summary>Pixels for one quarter note (960 ticks).</summary>
    public double BeatWidth
    {
        get => beatWidth;
        set
        {
            beatWidth = value;
            ClampAll();
        }
    }

    /// <summary>Pixels for one semitone row, from 6 to 60.</summary>
    public double RowHeight
    {
        get => rowHeight;
        set
        {
            rowHeight = value;
            ClampAll();
        }
    }

    /// <summary>The tick at the left edge of the grid.</summary>
    public long ScrollTick
    {
        get => scrollTick;
        set
        {
            scrollTick = value;
            ClampAll();
        }
    }

    /// <summary>The pitch value at the top edge of the grid (rows go from 127 at the top down to 0).</summary>
    public double TopPitch
    {
        get => topPitch;
        set
        {
            topPitch = value;
            ClampAll();
        }
    }

    public double PixelsPerTick => beatWidth / TicksPerBeat;

    public double GridWidth => Math.Max(0, width - KeyColumnWidth);

    public double GridHeight => Math.Max(0, height - RulerHeight - laneHeight);

    /// <summary>The y where the lane panel starts (the area's height when no lane is shown).</summary>
    public double LaneTop => height - laneHeight;

    /// <summary>The ticks from the left to the right edge of the grid.</summary>
    public (long From, long To) VisibleTicks => (scrollTick, scrollTick + (long)Math.Ceiling(GridWidth / PixelsPerTick));

    /// <summary>The lowest and highest pitch row that shows (at least in part), kept inside 0 to 127.</summary>
    public (int Low, int High) VisiblePitches
    {
        get
        {
            int high = Math.Min(MaxPitch, PitchAt(RulerHeight));
            int low = Math.Max(0, PitchAt(RulerHeight + GridHeight - TinyAmount));
            return (low, Math.Max(low, high));
        }
    }

    /// <summary>The song length is needed to limit zoom and scrolling.</summary>
    public void SetSong(RollTimeMap songTime)
    {
        time = songTime;
        ClampAll();
    }

    public double XOf(long tick) => KeyColumnWidth + ((tick - scrollTick) * PixelsPerTick);

    public long TickAt(double x) => scrollTick + (long)Math.Round((x - KeyColumnWidth) / PixelsPerTick);

    /// <summary>The y of the top of the pitch's row.</summary>
    public double YOf(int pitch) => RulerHeight + ((topPitch - pitch) * rowHeight);

    /// <summary>The pitch whose row holds y (not limited to 0 to 127).</summary>
    public int PitchAt(double y) => (int)Math.Ceiling(topPitch - ((y - RulerHeight) / rowHeight) - TinyAmount);

    /// <summary>Zooms in time by the factor (above 1 = wider beats) and keeps the tick under x where it is.</summary>
    public void ZoomTimeAt(double x, double factor)
    {
        if (factor <= 0)
        {
            return;
        }

        double offsetTicks = (x - KeyColumnWidth) / PixelsPerTick;
        double tickUnderX = scrollTick + offsetTicks;
        beatWidth *= factor;
        ClampBeatWidth();
        scrollTick = (long)Math.Round(tickUnderX - ((x - KeyColumnWidth) / PixelsPerTick));
        ClampAll();
    }

    /// <summary>Zooms the rows by the factor and keeps the pitch under y where it is.</summary>
    public void ZoomPitchAt(double y, double factor)
    {
        if (factor <= 0)
        {
            return;
        }

        double pitchUnderY = topPitch - ((y - RulerHeight) / rowHeight);
        rowHeight *= factor;
        ClampRowHeight();
        topPitch = pitchUnderY + ((y - RulerHeight) / rowHeight);
        ClampAll();
    }

    /// <summary>Scrolls by pixels: a positive dx moves later in the song, a positive dy moves down to lower pitches.</summary>
    public void ScrollBy(double dx, double dy)
    {
        scrollTick += (long)Math.Round(dx / PixelsPerTick);
        topPitch -= dy / rowHeight;
        ClampAll();
    }

    /// <summary>
    /// Shows all the notes with a row of room above and below and a beat of room left and right. Without notes it shows
    /// bars 1 to 4 around middle C.
    /// </summary>
    public void FitTo(IEnumerable<RollNote> notes, RollTimeMap songTime)
    {
        time = songTime;
        var noteList = notes.ToList();
        if (noteList.Count == 0)
        {
            FitToEmptySong();
            return;
        }

        long firstTick = noteList.Min(note => note.Start);
        long lastTick = noteList.Max(note => note.Start + note.SoundTicks);
        int lowPitch = noteList.Min(note => note.Pitch);
        int highPitch = noteList.Max(note => note.Pitch);
        FitToRange(firstTick - TicksPerBeat, lastTick + TicksPerBeat, lowPitch - 1, highPitch + 1);
    }

    /// <summary>Puts the tick and the pitch's row in the middle of the grid (FR-A22).</summary>
    public void CenterOn(long tick, int pitch)
    {
        scrollTick = tick - (long)Math.Round(GridWidth / PixelsPerTick / 2);
        topPitch = pitch - 0.5 + (GridHeight / rowHeight / 2);
        ClampAll();
    }

    private void FitToEmptySong()
    {
        int lastBar = Math.Min(EmptySongBars, Math.Max(1, time.BarCount)) - 1;
        long endTick = time.BarCount == 0 ? EmptySongBars * 4L * TicksPerBeat : time.BarEnd(lastBar);
        long startTick = time.BarCount == 0 ? 0 : time.BarStart(0);
        beatWidth = GridWidth / ((endTick - startTick) / (double)TicksPerBeat);
        ClampBeatWidth();
        CenterOn((startTick + endTick) / 2, MiddleC);
    }

    /// <summary>Zooms so the tick range and the pitch range (both ends included) fill the grid, and centres them.</summary>
    private void FitToRange(long fromTick, long toTick, int lowPitch, int highPitch)
    {
        beatWidth = GridWidth / ((toTick - fromTick) / (double)TicksPerBeat);
        ClampBeatWidth();
        rowHeight = GridHeight / (highPitch - lowPitch + 1);
        ClampRowHeight();
        double middlePitch = (lowPitch - 1 + highPitch) / 2.0;
        scrollTick = (fromTick + toTick) / 2 - (long)Math.Round(GridWidth / PixelsPerTick / 2);
        topPitch = middlePitch + (GridHeight / rowHeight / 2);
        ClampAll();
    }

    private void ClampAll()
    {
        ClampBeatWidth();
        ClampRowHeight();
        ClampScrollTick();
        ClampTopPitch();
    }

    /// <summary>The widest beat fills the grid; the narrowest shows the whole song. Skipped while the grid has no size.</summary>
    private void ClampBeatWidth()
    {
        if (GridWidth <= 0)
        {
            return;
        }

        double widest = GridWidth;
        double narrowest = SmallestBeatWidth;
        if (time.SongEnd > 0)
        {
            narrowest = Math.Max(narrowest, GridWidth * TicksPerBeat / time.SongEnd);
        }

        beatWidth = Math.Clamp(beatWidth, Math.Min(narrowest, widest), widest);
    }

    private void ClampRowHeight() => rowHeight = Math.Clamp(rowHeight, MinRowHeight, MaxRowHeight);

    private void ClampScrollTick()
    {
        if (GridWidth <= 0)
        {
            scrollTick = Math.Max(0, scrollTick);
            return;
        }

        long visibleTicks = (long)Math.Ceiling(GridWidth / PixelsPerTick);
        long room = BarsOfRoomAfterSong * LastBarTicks();
        long latest = Math.Max(0, time.SongEnd + room - visibleTicks);
        scrollTick = Math.Clamp(scrollTick, 0, latest);
    }

    private long LastBarTicks() =>
        time.BarCount == 0 ? 4L * TicksPerBeat : time.BarEnd(time.BarCount - 1) - time.BarStart(time.BarCount - 1);

    /// <summary>Rows 127 down to 0 cover the values from 127 to -1; the grid never shows more than that.</summary>
    private void ClampTopPitch()
    {
        double visibleRows = GridHeight / rowHeight;
        double lowest = Math.Min(MaxPitch, visibleRows - 1);
        topPitch = Math.Clamp(topPitch, lowest, MaxPitch);
    }
}
