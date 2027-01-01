namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// What part of the song the piano roll shows and how it is zoomed. All values are in device-independent pixels (DIPs) and ticks
/// (a quarter note is 960); the painter multiplies by <see cref="Scale"/> for device pixels. Plain math, no WPF types.
/// The roll area is: the ruler on top, the key column on the left, the note grid in the middle, the lane panel at the bottom.
/// A pitch row covers the pitch values (pitch - 1, pitch]; <see cref="TopPitch"/> is the value at the top edge of the grid.
/// On a drum staff (<see cref="DrumRows"/> set) the vertical values are the slots of the drum rows (0 = bottom row) instead of pitches, so the
/// pitch-based methods take and give drum sounds and every method keeps working in rows.
/// </summary>
public sealed class RollViewport
{
    public const double KeyColumnWidth = 48;
    /// <summary>The strip above the bar numbers that shows the song's section names (FR-A33).</summary>
    public const double SectionRowHeight = 14;

    /// <summary>The bar numbers, beat ticks, tempo and time-signature marks and repeat signs, under the section strip.</summary>
    public const double BarRowHeight = 24;

    /// <summary>The strip under the bar numbers that shows the song's chord names (FR-S14).</summary>
    public const double ChordRowHeight = 14;

    /// <summary>Where the chord strip begins: under the section strip and the bar numbers' row.</summary>
    public const double ChordRowTop = SectionRowHeight + BarRowHeight;

    public const double RulerHeight = ChordRowTop + ChordRowHeight;
    public const double MinRowHeight = 6;
    public const double MaxRowHeight = 60;
    public const int MaxPitch = 127;

    /// <summary>How far the roll scrolls sideways past the last bar, in bars of the last bar's length (FR-A19); drawing there adds bars (FR-A21).</summary>
    public const int BarsOfRoomAfterSong = 2;

    private const int TicksPerBeat = 960;
    private const double SmallestBeatWidth = 0.5;
    private const int EmptySongBars = 4;
    private const int MiddleC = 60;
    private const double TinyAmount = 1e-9;
    private const int NoRow = -1;

    private double width;
    private double height;
    private double laneHeight;
    private double beatWidth = 60;
    private double rowHeight = 14;
    private long scrollTick;

    // The part of a tick that scrolling rounded away, and the place and zoom it belongs to.
    private (long Tick, double BeatWidth, double Ticks) scrollRest;
    private double topPitch = MaxPitch;
    private RollTimeMap time = RollTimeMap.From(new AlphaTab.Model.Score());
    private RollDrumRows? drumRows;
    private RollFold? fold;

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

    /// <summary>
    /// The rows of a drum staff (FR-R01), or null on a staff with pitches. While set, the vertical axis counts rows (slots) and <see cref="YOf"/> and
    /// <see cref="PitchAt"/> turn drum sounds into rows and back. Set it again with new rows after an edit.
    /// </summary>
    public RollDrumRows? DrumRows
    {
        get => drumRows;
        set
        {
            drumRows = value;
            ClampAll();
        }
    }

    /// <summary>
    /// The folded rows of a scale (FR-I10), or null when every pitch has its row. While set (and the staff is no drum staff) the vertical axis counts the folded rows (slots)
    /// and <see cref="YOf"/> and <see cref="PitchAt"/> turn pitches into rows and back; a pitch outside the scale has no row. Change it with <see cref="FoldTo"/>.
    /// </summary>
    public RollFold? Fold => fold;

    /// <summary>Folds the rows to a scale, or unfolds them with null, and keeps the pitch in the middle of the grid where it was.</summary>
    public void FoldTo(RollFold? newFold)
    {
        int middlePitch = drumRows is null ? Math.Clamp(PitchAt(RulerHeight + (GridHeight / 2)), 0, MaxPitch) : 0;
        fold = newFold;
        if (drumRows is null)
        {
            topPitch = RowValueNear(middlePitch) - 0.5 + (GridHeight / rowHeight / 2);
        }

        ClampAll();
    }

    /// <summary>The display scale (device pixels per DIP), kept for the painter.</summary>
    public double Scale { get; set; } = 1;

    /// <summary>True when the points of the pitch curves are drawn, labelled and can be picked (FR-F14); the curves themselves always show.</summary>
    public bool ShowCurvePoints { get; set; } = true;

    /// <summary>The length of the grid step in ticks (0: not known), which keeps a drum hit narrower than the time between two steps (<see cref="RollHitTest.DrumHitWidth"/>).</summary>
    public int GridStepTicks { get; set; }

    /// <summary>The techniques whose notes are lit while the others are dimmed (FR-Q31); <see cref="RollMark.None"/> lights every note.</summary>
    public RollMark HighlightMarks { get; set; }

    /// <summary>A chord whose fretted notes lie more than this many frets apart is marked as a wide stretch (FR-Q34).</summary>
    public int WidestStretch { get; set; } = RollMarks.DefaultWidestStretch;

    /// <summary>The curve a drag of a point is making now, drawn instead of the note's own (FR-F03); null when no point is dragged.</summary>
    public RollCurvePreview? CurvePreview { get; set; }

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

    /// <summary>The value at the top edge of the grid (rows go from 127 at the top down to 0; on a drum staff from the top slot down to 0).</summary>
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

    /// <summary>True for a point of the note grid: not the keys, not the ruler and not the lane.</summary>
    public bool IsInGrid(double x, double y) => x >= KeyColumnWidth && x < width && y >= RulerHeight && (laneHeight <= 0 || y < LaneTop);

    /// <summary>The point moved into the part of the grid that shows, so a menu opened at a note out of sight stays on the roll.</summary>
    public (double X, double Y) PointInGrid(double x, double y)
    {
        double right = Math.Max(KeyColumnWidth, width);
        double bottom = RulerHeight + GridHeight;
        return (Math.Clamp(x, KeyColumnWidth, right), Math.Clamp(y, RulerHeight, bottom));
    }

    /// <summary>The ticks from the left to the right edge of the grid.</summary>
    public (long From, long To) VisibleTicks => (scrollTick, scrollTick + (long)Math.Ceiling(GridWidth / PixelsPerTick));

    /// <summary>The highest value of the vertical axis: 127, or the top slot of the drum rows or of the folded rows.</summary>
    public int HighestValue
    {
        get
        {
            if (drumRows is not null)
            {
                return Math.Max(0, drumRows.Count - 1);
            }

            return fold is null ? MaxPitch : Math.Max(0, fold.Count - 1);
        }
    }

    /// <summary>The lowest and highest row that shows (at least in part), kept inside the axis: pitches 0 to 127, or the slots of the drum rows.</summary>
    public (int Low, int High) VisiblePitches
    {
        get
        {
            int high = Math.Min(HighestValue, ValueAt(RulerHeight));
            int low = Math.Max(0, ValueAt(RulerHeight + GridHeight - TinyAmount));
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

    /// <summary>The y of the top of the pitch's row (a drum sound's row on a drum staff; a sound without a row is below the grid).</summary>
    public double YOf(int pitch) => YOfValue(ValueOf(pitch));

    /// <summary>The y of the top of the row of a value of the vertical axis (pitch, or slot on a drum staff).</summary>
    public double YOfValue(int value) => RulerHeight + ((topPitch - value) * rowHeight);

    /// <summary>
    /// The lowest and highest pitch of the rows that show (at least in part): <see cref="VisiblePitches"/>, or with folded rows the pitches of the lowest and the highest
    /// shown row. What a painter asks the notes for.
    /// </summary>
    public (int Low, int High) VisiblePitchRange
    {
        get
        {
            var (low, high) = VisiblePitches;
            if (fold is null || drumRows is not null)
            {
                return (low, high);
            }

            return (fold.PitchAtSlot(low) ?? 0, fold.PitchAtSlot(high) ?? MaxPitch);
        }
    }

    /// <summary>
    /// The pitch whose row holds y (not limited to 0 to 127); on a drum staff the drum of the row, or -1 where there is no row; with folded rows the pitch of the
    /// shown row nearest to y.
    /// </summary>
    public int PitchAt(double y)
    {
        if (drumRows is not null)
        {
            return drumRows.SoundAtSlot(ValueAt(y)) ?? NoRow;
        }

        if (fold is null)
        {
            return ValueAt(y);
        }

        int slot = Math.Clamp(ValueAt(y), 0, Math.Max(0, fold.Count - 1));
        return fold.PitchAtSlot(slot) ?? NoRow;
    }

    /// <summary>The pitch of the row of a value of the vertical axis (a pitch, or a slot of the drum rows or of the folded rows); -1 where there is no such row.</summary>
    public int PitchOfValue(int value)
    {
        if (drumRows is not null)
        {
            return drumRows.SoundAtSlot(value) ?? NoRow;
        }

        return fold is null ? value : fold.PitchAtSlot(value) ?? NoRow;
    }

    /// <summary>The value of the vertical axis (pitch, or slot on a drum staff) whose row holds y, not limited to the rows.</summary>
    public int ValueAt(double y) => (int)Math.Ceiling(topPitch - ((y - RulerHeight) / rowHeight) - TinyAmount);

    /// <summary>The value of the vertical axis a pitch has: the pitch itself, or its slot on a drum staff (-1 for a sound without a row).</summary>
    public int ValueOf(int pitch)
    {
        if (drumRows is not null)
        {
            return drumRows.SlotOf(pitch) ?? NoRow;
        }

        return fold is null ? pitch : fold.SlotOf(pitch) ?? NoRow;
    }

    /// <summary>Like <see cref="ValueOf"/>, but a pitch whose row is folded away gets the nearest shown row: where the view puts its middle or fits the notes.</summary>
    public int RowValueNear(int pitch) => fold is not null && drumRows is null ? fold.SlotNear(pitch) : ValueOf(pitch);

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

    /// <summary>Scrolls in time by the width the roll shows: -1 back, 1 on.</summary>
    public void ScrollByShownWidth(int direction) => ScrollBy(direction * GridWidth, 0);

    /// <summary>Scrolls by pixels: a positive dx moves later in the song, a positive dy moves down to lower pitches.</summary>
    public void ScrollBy(double dx, double dy)
    {
        // A slow drag is many small steps: what one step rounds away goes to the next, unless the view was moved or zoomed another way since.
        bool isSameView = scrollRest.Tick == scrollTick && scrollRest.BeatWidth == beatWidth;
        double wanted = (dx / PixelsPerTick) + (isSameView ? scrollRest.Ticks : 0);
        long whole = (long)Math.Round(wanted);
        long target = scrollTick + whole;
        scrollTick = target;
        topPitch -= dy / rowHeight;
        ClampAll();
        // At the start or the end the rest is dropped, so the way back moves at once.
        scrollRest = (scrollTick, beatWidth, scrollTick == target ? wanted - whole : 0);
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
        int lowPitch = noteList.Min(note => RowValueNear(note.Pitch));
        int highPitch = noteList.Max(note => RowValueNear(note.Pitch));
        FitToRange(firstTick - TicksPerBeat, lastTick + TicksPerBeat, lowPitch - 1, highPitch + 1);
    }

    /// <summary>Puts the tick and the pitch's row in the middle of the grid (FR-A22).</summary>
    public void CenterOn(long tick, int pitch)
    {
        scrollTick = tick - (long)Math.Round(GridWidth / PixelsPerTick / 2);
        topPitch = RowValueNear(pitch) - 0.5 + (GridHeight / rowHeight / 2);
        ClampAll();
    }

    /// <summary>Puts the pitch's row in the middle of the grid; the time and the zoom stay.</summary>
    public void CenterRow(int pitch)
    {
        topPitch = RowValueNear(pitch) - 0.5 + (GridHeight / rowHeight / 2);
        ClampAll();
    }

    private void FitToEmptySong()
    {
        int lastBar = Math.Min(EmptySongBars, Math.Max(1, time.BarCount)) - 1;
        long endTick = time.BarCount == 0 ? EmptySongBars * 4L * TicksPerBeat : time.BarEnd(lastBar);
        long startTick = time.BarCount == 0 ? 0 : time.BarStart(0);
        beatWidth = GridWidth / ((endTick - startTick) / (double)TicksPerBeat);
        ClampBeatWidth();
        CenterOn((startTick + endTick) / 2, drumRows?.SoundAtSlot(HighestValue / 2) ?? MiddleC);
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

    /// <summary>Rows 127 down to 0 cover the values from 127 to -1 (on a drum staff the top slot down to 0); the grid never shows more than that.</summary>
    private void ClampTopPitch()
    {
        double visibleRows = GridHeight / rowHeight;
        double lowest = Math.Min(HighestValue, visibleRows - 1);
        topPitch = Math.Clamp(topPitch, lowest, HighestValue);
    }
}
