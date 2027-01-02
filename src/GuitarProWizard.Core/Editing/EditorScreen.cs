using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a tick of the backup timer does (<see cref="EditorBackups.TickFor"/>).</summary>
public enum BackupTick { Nothing, Copy, RemoveCopies }

/// <summary>A change that a window only shows: how it is taken back, and whether the song had unsaved changes before it.</summary>
public sealed record ShownChange(Action TakeBack, bool HadUnsavedChanges);

/// <summary>A drawn line and where its top left corner is in the window's pixels.</summary>
public sealed record PlacedLine(EditorLine Line, double X, double Y);

/// <summary>
/// What the Editor area shows of one open song: a window of bars drawn by <see cref="EditorPage"/> (the window starts at
/// <see cref="FirstBar"/>, scrolling moves it), at a zoom, in one of the two layouts, with all or chosen tracks. The window
/// is drawn into one bitmap the size of the area. After an edit only the changed lines are drawn again at once
/// (<see cref="Apply"/> then <see cref="Draw"/>); <see cref="Settle"/> then draws the whole window so line breaks are right.
/// </summary>
public sealed class EditorScreen : IDisposable
{
    public const double SmallestZoom = 0.3;
    public const double LargestZoom = 2;
    private const double ZoomStep = 0.1;

    /// <summary>The zoom steps of + and -: 30 % to 200 % in tens.</summary>
    public static readonly IReadOnlyList<double> ZoomSteps =
        [.. Enumerable.Range(0, (int)Math.Round((LargestZoom - SmallestZoom) / ZoomStep) + 1).Select(step => Math.Round(SmallestZoom + (step * ZoomStep), 2))];

    private const int MostLinesRedrawnAtOnce = 2;
    private const double MarginPixels = 12;
    private const double BarsPerLineGuess = 4;

    // How far one step scrolls inside a line higher than the area, as a share of the area: less than all of it, so nothing is skipped.
    private const double LineScrollShare = 0.8;
    private const string NotDrawn = "These bars could not be drawn. Your song is not changed. Scroll to other bars to go on.";

    private readonly Score score;
    private readonly MarksBesideFile marksBesideFile;
    private List<int> shownTracks;
    private List<Track> knownTracks;
    private EditorPage? page;
    private bool needsSettle;
    private bool problemLogged;
    private bool isSyncing;
    private const int NoBar = -1;
    private int openRunDrawn = NoBar;
    private bool keepsRestsClosed;
    private bool showsCursorInOpenedRest;
    private bool isRedrawDue;
    private int windowStart = -1;
    private int revisionInLine;
    private List<PlacedLine> placed = [];

    /// <summary>The first bars of the lines of the page layout, in order, from the bar the line breaks were fixed at (bar 1, or the window's start after a new size, zoom or undo); the window starts only at one of them.</summary>
    private readonly List<int> lineStarts = [0];

    // A jump this many drawings past the last known line start is not worth drawing all the bars up to it.
    private const int FarDrawings = 3;

    public EditorScreen(EditorSong song)
    {
        score = song.Score;
        LoadMarksBeside(song);
        History = new EditHistory(score);
        marksBesideFile = new MarksBesideFile(score, History, () => SongPath());
        // The first listener: the ones after it draw the window, which reads the cursor and the selection.
        History.Changed += BringInLine;
        Cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, 0);
        History.PlaceSource = () => Cursor.Place;
        Selection.LockedVoice = () => EditOneVoice ? Cursor.ActiveVoice : null;
        Cursor.ActiveVoiceChanged += ShowEditedVoice;
        Entry = new NoteEntry(score, History, Cursor);
        LengthProblems = BarRules.FindLengthProblems(score);
        Review = StartReview(song.AudioCheck);
        shownTracks = Enumerable.Range(0, score.Tracks.Count).ToList();
        knownTracks = [.. score.Tracks];
        Mixer = new TrackMixer(score);
    }

    // A restored copy brings its own ranges, parts and colours: those beside the file go by the track numbers of the last save.
    private void LoadMarksBeside(EditorSong song)
    {
        if (song.HasOwnMarks)
        {
            SongParts.Store.Load(song.FilePath, score, loadsParts: false);
            return;
        }

        TrackRanges.Store.Load(song.FilePath, score);
        SongParts.Store.Load(song.FilePath, score);
        TrackColours.Store.Load(song.FilePath, score);
    }

    public EditHistory History { get; }

    /// <summary>Mute and Solo of the tracks, for this session only.</summary>
    public TrackMixer Mixer { get; }

    /// <summary>Checking the unsure notes of a song made from audio; null for any other song, and for one whose notes are all checked.</summary>
    public AudioReview? Review { get; }

    public Score Score => score;

    /// <summary>Where typing goes; drawn on top of the music (<see cref="EditorOverlay"/>), so moving it never draws the music again.</summary>
    public EditorCursor Cursor { get; }

    public Selection Selection { get; } = new();

    /// <summary>Typing at the cursor: lengths, rests, frets. Its results go to <see cref="Finish"/> so the music is drawn again.</summary>
    public NoteEntry Entry { get; }

    /// <summary>The bars whose voices are shorter or longer than the bar (red marks); looked up again after every edit, never changed by opening.</summary>
    public IReadOnlyList<BarLengthProblem> LengthProblems { get; private set; }

    /// <summary>The path of the file the song is saved in now ("" while it has none); the track colours are kept under it (the window sets it).</summary>
    public Func<string> SongPath { get; set; } = () => "";

    /// <summary>The change a window shows in the music now, not yet accepted; null when none is shown.</summary>
    public ShownChange? ShownChange { get; set; }

    /// <summary>Raised after a track was given a colour or lost it: the strip, the overview and the roll draw it again.</summary>
    public event Action? TrackColoursChanged;

    /// <summary>
    /// Gives the track one of the eight colours (0 to 7), or takes its colour away with null. A colour is no edit of the song, so it is not an undo step; it is kept at once
    /// beside the song file when the song has one (<see cref="TrackColourStore"/>), else with the next save.
    /// </summary>
    public EditResult SetTrackColour(int track, int? colour)
    {
        if (track < 0 || track >= score.Tracks.Count || colour is < 0 || colour >= TrackColours.Names.Count)
        {
            return EditResult.Refused("This track or colour does not exist.");
        }

        TrackColours.Set(score.Tracks[track], colour);
        marksBesideFile.KeepColours();
        TrackColoursChanged?.Invoke();
        return EditResult.Done([]);
    }

    /// <summary>After the Parts window: parts are no edit of the song, so they are kept beside its file at once, as far as that is safe.</summary>
    public void KeepParts() => marksBesideFile.KeepParts();

    /// <summary>The Check bar lengths marks (a + or - above the bar number) are on; the song is not changed, and it lasts until the song is closed or the check is switched off.</summary>
    public bool ShowsBarLengthMarks { get; set; }

    private IReadOnlyList<BarLengthProblem>? marksSource;
    private IReadOnlyList<SongCheckProblem> marks = [];

    /// <summary>The wrong bar lengths the marks stand for (<see cref="SongCheck.BarLengths"/>), looked up again only after an edit (<see cref="LengthProblems"/> is a new list then).</summary>
    public IReadOnlyList<SongCheckProblem> BarLengthMarks
    {
        get
        {
            if (!ReferenceEquals(marksSource, LengthProblems))
            {
                marksSource = LengthProblems;
                marks = SongCheck.BarLengths(score);
            }

            return marks;
        }
    }

    /// <summary>The bar at the top (or left) of the window, 0-based.</summary>
    public int FirstBar
    {
        get => firstBar;
        private set
        {
            // The offset is inside the first line of the page, so another first line starts at its top (the line view has one line).
            if (value != firstBar && Layout == EditorLayout.Page)
            {
                TopOffsetPixels = 0;
            }

            firstBar = value;
        }
    }

    private int firstBar;

    /// <summary>How far the window is scrolled down inside its first line, in pixels (0 = the line's top is shown).</summary>
    public double TopOffsetPixels { get; private set; }

    public double Zoom { get; private set; } = 1;

    /// <summary>The page layout's sheet fills the area's width: the zoom follows the area's size (30 % to 200 %). + and - end it.</summary>
    public bool FitsWidth { get; private set; }

    public EditorLayout Layout { get; private set; } = EditorLayout.Page;

    public bool HideEmptyStaves { get; private set; }

    public EditorColours? Colours { get; private set; }

    /// <summary>Voices 2 to 4 are drawn in their own colours (View menu, Colour voices); the screen only, never the song or the print.</summary>
    public bool ColourVoices { get; private set; } = true;

    /// <summary>Edit one voice (View menu): the active voice is drawn in full and is the only one a click picks, the others are faded; off by default; the screen only, never the song or the print.</summary>
    public bool EditOneVoice { get; private set; }

    /// <summary>Hide empty rests (View menu): the whole-bar rests of voices 2 to 4 are not drawn; the rests stay in the song; the screen only.</summary>
    public bool HideEmptyRests { get; private set; }

    /// <summary>Multi-bar rests (View menu): two or more empty bars are drawn as one number over a thick bar, and open while the cursor is in them; the screen only, the song is never changed.</summary>
    public bool MultiBarRests { get; private set; }

    /// <summary>
    /// On while the song plays: a multi-bar rest stays one number although the play line moves the cursor through it. Off again, the rest under the cursor opens and
    /// the next drawing shows the cursor's bar, which can now lie further down.
    /// </summary>
    public bool KeepsRestsClosed
    {
        get => keepsRestsClosed;
        set
        {
            showsCursorInOpenedRest = keepsRestsClosed && !value;
            keepsRestsClosed = value;
        }
    }

    /// <summary>Concert pitch (View menu): every staff is drawn at the sounding pitch instead of its track's written pitch; off by default; the song's notes and written pitches never change.</summary>
    public bool ConcertPitch { get; private set; }

    /// <summary>The music must be drawn again at once although no edit was made: the active voice changed while Edit one voice fades the others. <see cref="Draw"/> clears it.</summary>
    public bool IsRedrawDue
    {
        // A hidden score is not drawn; the wish is kept until it shows again.
        get => !IsScoreHidden && (isRedrawDue || OpenRunChanged());
        private set => isRedrawDue = value;
    }

    /// <summary>The window shows only the piano roll: an edit only notes which lines changed, and nothing is drawn.</summary>
    public bool IsScoreHidden { get; set; }

    /// <summary>What the score's scroll bars show: the last bar's number, how many bars are in view and how far the page goes sideways.</summary>
    public (int LastBar, int BarsInView, double SidePixels) ScrollRange => (Math.Max(0, score.MasterBars.Count - 1), BarsInView, SideScrollPixels);

    /// <summary>The track that edits go to: the cursor's track. Choosing one (the drop-down) puts the cursor in it, at the same bar; the selection ends.</summary>
    public int ActiveTrack
    {
        get => Cursor.Track;
        set
        {
            if (value == Cursor.Track || value < 0 || value >= score.Tracks.Count)
            {
                return;
            }

            Selection.Clear();
            Cursor.GoToTrack(value);
            ShowCursorTrack();
        }
    }

    public IReadOnlyList<int> ShownTracks => shownTracks;

    private readonly List<string> partNotes = [];

    /// <summary>Shows only the tracks of the part (null is All tracks); the cursor goes to the part's first track when it was in another one.</summary>
    public void ShowPart(SongPart? part)
    {
        var indexes = SongParts.IndexesOf(score, part);
        if (indexes.Count == 0)
        {
            return;
        }

        if (!indexes.Contains(Cursor.Track))
        {
            ActiveTrack = indexes[0];
        }

        SetTracks(indexes);
    }

    /// <summary>The sentences about parts deleted since the last call (a part whose last track was deleted); they are handed over once.</summary>
    public IReadOnlyList<string> TakePartNotes()
    {
        var notes = partNotes.ToList();
        partNotes.Clear();
        return notes;
    }

    /// <summary>The grid step of the piano roll, for the roll's tools that cut or place notes by the grid (Split notes at the grid, Duplicate after, Set length); the roll sets it when its grid step changes.</summary>
    public RollGridStep RollGridChoice { get; set; } = RollChoices.GridStepNamed(null);

    /// <summary>The loudness of the last note touched in the roll, which its new notes take.</summary>
    public RollLoudnessMemory RollLoudness { get; } = new();

    /// <summary>The velocity points that Increase velocity and Decrease velocity change the selected notes by; the window sets a function that reads the Settings page (the setting can change while a song is open).</summary>
    public Func<int> VelocityStep { get; set; } = () => EditorSettings.DefaultVelocityStep;

    /// <summary>Where New part saves its song and what happens to it afterwards; the window sets it, null where nothing can be saved (the tool then says so).</summary>
    public NewPartTarget? PartTarget { get; set; }

    /// <summary>Where Export selection MIDI asks for its file and saves; the window sets it, null where nothing can be saved (the tool then says so).</summary>
    public MidiExportTarget? MidiExportTarget { get; set; }

    /// <summary>The piano roll's view commands (loops, Stop all sound, Hide empty drum rows) as the roll runs them; the window sets it, null where there is no roll (the tools then say so).</summary>
    public IRollViewHost? RollView { get; set; }

    /// <summary>The tempo mark (bar from 0, place in the bar) that the Tempo changes window opens with, when a click asked for one; else null.</summary>
    public (int Bar, double RatioPosition)? TempoMarkToShow { get; set; }

    /// <summary>The velocities that Copy lane values last copied, in time order (FR-K19); empty before the first copy.</summary>
    public IReadOnlyList<int> LaneClipboard { get; set; } = [];

    /// <summary>
    /// The roll's notes of the active track as they were before the tool whose dialog is open showed its change (FR-L07), so the roll can draw them
    /// faintly; null while no change is shown. <see cref="ToolTrial"/> sets and clears it.
    /// </summary>
    public RollModel? TrialOriginal { get; set; }

    /// <summary>"Tracks: all 3" or "Tracks: 2 of 3".</summary>
    public string TracksText => shownTracks.Count == score.Tracks.Count ? $"Tracks: all {score.Tracks.Count}" : $"Tracks: {shownTracks.Count} of {score.Tracks.Count}";

    public int WidthPixels { get; private set; } = 1000;

    public int HeightPixels { get; private set; } = 600;

    public double PixelScale { get; private set; } = 1;

    /// <summary>Window pixels per drawing unit: the zoom, the screen's pixel scale and the Guitar Pro size at 100 % (<see cref="EditorSheet.BaseScale"/>).</summary>
    public double DrawScale => Zoom * PixelScale * EditorSheet.BaseScale;

    /// <summary>The lines in the last drawn bitmap, with their places in it.</summary>
    public IReadOnlyList<PlacedLine> Placed => placed;

    /// <summary>The plain sentence when the window could not be drawn (the area is then empty); "" when it was drawn.</summary>
    public string DrawProblem { get; private set; } = "";

    public void SetViewport(int widthPixels, int heightPixels, double pixelScale)
    {
        if (widthPixels == WidthPixels && heightPixels == HeightPixels && pixelScale == PixelScale)
        {
            return;
        }

        WidthPixels = Math.Max(1, widthPixels);
        HeightPixels = Math.Max(1, heightPixels);
        PixelScale = pixelScale;
        FitZoomToWidth();
        Forget();
    }

    /// <summary>Shows these tracks (at least one; a track that is not in the song is left out).</summary>
    public void SetTracks(IEnumerable<int> tracks)
    {
        var chosen = tracks.Where(track => track >= 0 && track < score.Tracks.Count).Distinct().Order().ToList();
        shownTracks = chosen.Count > 0 ? chosen : shownTracks;
        knownTracks = [.. score.Tracks];
        Forget();
    }

    /// <summary>The tracks ticked in the track strip. A hidden track never keeps the cursor: it goes to the nearest shown track, at the same bar.</summary>
    public void SetTickedTracks(IEnumerable<int> tracks)
    {
        SetTracks(tracks);
        if (!shownTracks.Contains(Cursor.Track))
        {
            ActiveTrack = shownTracks.MinBy(track => Math.Abs(track - Cursor.Track));
        }
    }

    /// <summary>True when the cursor's track cannot have tab (its first staff is not stringed and not percussion, a piano): there the letters A to G write notes.</summary>
    public bool LettersWriteNotes => score.Tracks[Cursor.Track].Staves[0] is { IsStringed: false, IsPercussion: false };

    /// <summary>Shows the cursor's track again when it was hidden (the cursor was sent there: the musician works in that track).</summary>
    public void ShowCursorTrack()
    {
        if (!shownTracks.Contains(Cursor.Track))
        {
            SetTracks([.. shownTracks, Cursor.Track]);
        }
    }

    /// <summary>
    /// After a change of the track list (and its undo): the shown flags go with their tracks, not with their places in the list. A track the window did not
    /// know (a new one, or one that Undo brought back) is shown; when nothing would be left, all tracks are.
    /// </summary>
    private void KeepShownTracksWithTheirTracks()
    {
        var current = score.Tracks.ToList();
        if (current.SequenceEqual(knownTracks))
        {
            return;
        }

        var known = knownTracks.ToHashSet();
        var shownBefore = shownTracks.Where(index => index < knownTracks.Count).Select(index => knownTracks[index]).ToHashSet();
        var shownNow = current.Select((track, index) => (track, index))
            .Where(pair => shownBefore.Contains(pair.track) || !known.Contains(pair.track))
            .Select(pair => pair.index).ToList();
        shownTracks = shownNow.Count > 0 ? shownNow : [.. Enumerable.Range(0, current.Count)];
        bool isTrackGone = current.Count < knownTracks.Count;
        knownTracks = current;
        if (isTrackGone)
        {
            partNotes.AddRange(SongParts.DropGoneTracks(score));
        }

        Forget();
    }

    public void SetLayout(EditorLayout layout)
    {
        Layout = layout;
        TopOffsetPixels = 0;
        FitZoomToWidth();
        Forget();
    }

    public void SetHideEmptyStaves(bool hide)
    {
        HideEmptyStaves = hide;
        Forget();
    }

    public void SetColourVoices(bool colour)
    {
        ColourVoices = colour;
        Forget();
    }

    public void SetEditOneVoice(bool edit)
    {
        EditOneVoice = edit;
        Selection.LetGoOfOtherVoices(score);
        Forget();
    }

    public void SetHideEmptyRests(bool hide)
    {
        HideEmptyRests = hide;
        Forget();
    }

    public void SetConcertPitch(bool concert)
    {
        ConcertPitch = concert;
        Entry.ConcertPitch = concert;
        Forget();
    }

    public void SetMultiBarRests(bool collapse)
    {
        MultiBarRests = collapse;
        Forget();
    }

    private bool OpenRunChanged() => MultiBarRests && page is not null && OpenRunStart() != openRunDrawn;

    /// <summary>The first bar of the multi-bar rest the cursor is in, or -1 when Multi-bar rests is off, rests stay closed or the cursor's bar is drawn on its own. A change means the bars drawn open or close.</summary>
    private int OpenRunStart()
    {
        if (!MultiBarRests || KeepsRestsClosed || Cursor.Bar >= score.MasterBars.Count)
        {
            return -1;
        }

        var tracks = shownTracks.Where(track => track < score.Tracks.Count).Select(track => score.Tracks[track]).ToList();
        return MultiBarRestRuns.RunAt(score, tracks, 0, score.MasterBars.Count - 1, Cursor.Bar)?.First ?? -1;
    }

    /// <summary>The active voice changed: with Edit one voice on, the faded voices are others now, so the music is drawn again.</summary>
    private void ShowEditedVoice()
    {
        if (!EditOneVoice)
        {
            return;
        }

        Selection.LetGoOfOtherVoices(score);
        Forget();
        IsRedrawDue = true;
    }

    public void SetColours(EditorColours? colours)
    {
        Colours = colours;
        Forget();
    }

    /// <summary>
    /// The zoom step that many steps up (steps &gt; 0) or down (steps &lt; 0); stays at 30 % and 200 %. From a zoom between two steps
    /// (Fit width) the first step is the next one in that direction. Fit width ends.
    /// </summary>
    public void StepZoom(int steps)
    {
        FitsWidth = false;
        int index = steps > 0
            ? ZoomSteps.ToList().FindLastIndex(step => step <= Zoom + 0.001)
            : ZoomSteps.ToList().FindIndex(step => step >= Zoom - 0.001);
        Zoom = ZoomSteps[Math.Clamp(index + steps, 0, ZoomSteps.Count - 1)];
        Forget();
    }

    /// <summary>Sets the zoom (1 = 100 %), kept between 30 % and 200 %; Fit width ends.</summary>
    public void SetZoom(double zoom)
    {
        FitsWidth = false;
        Zoom = Math.Clamp(zoom, SmallestZoom, LargestZoom);
        Forget();
    }

    /// <summary>Fit width on or off. Off keeps the zoom it had.</summary>
    public void SetFitsWidth(bool fits)
    {
        FitsWidth = fits;
        FitZoomToWidth();
        Forget();
    }

    /// <summary>With Fit width on in the page layout, the zoom at which the sheet fills the area's width (whole percents).</summary>
    private void FitZoomToWidth()
    {
        if (!FitsWidth || Layout != EditorLayout.Page)
        {
            return;
        }

        double usablePixels = WidthPixels - (2 * MarginPixels * PixelScale);
        double fitting = Math.Floor(usablePixels / (EditorSheet.WidthPixels * PixelScale) * 100) / 100;
        Zoom = Math.Clamp(fitting, SmallestZoom, LargestZoom);
    }

    /// <summary>
    /// Scrolls so the window starts at this bar. In the page layout the window always starts at the first bar of a line of the
    /// song's own line breaks (worked out from bar 1, not from where the window happens to start), so lines never re-flow
    /// while the cursor moves; a bar in the middle of a line scrolls to the line's start (forward: to the next line).
    /// </summary>
    public void ScrollToBar(int bar)
    {
        int target = Math.Clamp(bar, 0, score.MasterBars.Count - 1);
        if (Layout != EditorLayout.Page)
        {
            FirstBar = PastTheFirstRest(target);
            return;
        }

        int lineStart = LineStartAtOrBefore(target);
        if (target > FirstBar && lineStart <= FirstBar)
        {
            lineStart = lineStarts.FirstOrDefault(start => start > FirstBar, lineStart);
        }

        FirstBar = lineStart;
    }

    /// <summary>In the one-line layout a step forward that stays inside the multi-bar rest at the start of the window goes to the bar after it, or nothing would move.</summary>
    private int PastTheFirstRest(int target)
    {
        if (target <= FirstBar || EnsurePage().JoinedRestAt(target) is not { } rest || rest.First > FirstBar)
        {
            return target;
        }

        return Math.Min(rest.Last + 1, score.MasterBars.Count - 1);
    }

    /// <summary>
    /// Scrolls by lines in the page layout (a line is a guess when it is not drawn yet), by 4 bars in the one-line layout. A line of the page that is
    /// higher than the area is scrolled inside first, one step at a time, and only its end leads on to the next line (and its top to the one before).
    /// </summary>
    public void ScrollLines(int lines)
    {
        if (Layout == EditorLayout.Page)
        {
            EnsureWindow();
            lines = TopScrollPixels > 0 ? Math.Sign(lines) : lines;
            if (ScrollInsideLineBy(lines))
            {
                return;
            }
        }

        if (lines < 0 && Layout == EditorLayout.Page)
        {
            ScrollLinesUp(-lines);
            return;
        }

        EnsureWindow();
        var drawn = page!.Lines;
        if (lines > 0 && drawn.Count > lines)
        {
            ScrollToBar(drawn[lines].FirstBar);
            return;
        }

        int barsPerLine = drawn.Count > 0 ? drawn[0].LastBar - drawn[0].FirstBar + 1 : (int)BarsPerLineGuess;
        ScrollToBar(FirstBar + (lines * (Layout == EditorLayout.Page ? barsPerLine : (int)BarsPerLineGuess)));
    }

    /// <summary>One line up is the line before the first one, whatever its length; a line higher than the area is come to at its end.</summary>
    private void ScrollLinesUp(int lines)
    {
        int before = FirstBar;
        for (int step = 0; step < lines; step++)
        {
            ScrollToBar(FirstBar - 1);
        }

        if (FirstBar != before)
        {
            EnsureWindow();
            TopOffsetPixels = TopScrollPixels;
        }
    }

    /// <summary>One step down (direction above 0) or up inside the first line; false when the line has no more to show that way.</summary>
    private bool ScrollInsideLineBy(int direction)
    {
        double before = TopOffsetPixels;
        ScrollInsideLine(before + (Math.Sign(direction) * HeightPixels * LineScrollShare));
        return TopOffsetPixels != before;
    }

    /// <summary>How far the first line can be scrolled: the part of it below the area's bottom edge (0 when it fits).</summary>
    public double TopScrollPixels
    {
        get
        {
            if (page is not { Lines.Count: > 0 })
            {
                return 0;
            }

            double lineBottom = (MarginPixels * PixelScale) + (page.Lines[0].Height * DrawScale);
            return Math.Max(0, Math.Ceiling(lineBottom - HeightPixels));
        }
    }

    /// <summary>Scrolls inside the first line to this offset (kept between 0 and <see cref="TopScrollPixels"/>); the next draw shows it.</summary>
    public void ScrollInsideLine(double offsetPixels) => TopOffsetPixels = Math.Clamp(offsetPixels, 0, TopScrollPixels);

    /// <summary>How many bars can be seen (the scroll bar's step and thumb).</summary>
    public int BarsInView => BarsSeen(placed) is { } seen ? seen.Last - seen.First + 1 : 1;

    /// <summary>
    /// The first and last bar that can be seen when the lines are at these places; null when there are none. The one long line of the line view is
    /// drawn far past the area's right edge, so there a bar counts only when its box ends inside the area; the first bar always counts.
    /// </summary>
    private (int First, int Last)? BarsSeen(List<PlacedLine> spots)
    {
        if (spots.Count == 0)
        {
            return null;
        }

        int first = spots[0].Line.FirstBar;
        if (Layout == EditorLayout.Page)
        {
            return (first, spots[^1].Line.LastBar);
        }

        var spot = spots[0];
        var cutOff = spot.Line.Bars.OrderBy(bar => bar.Bar)
            .FirstOrDefault(bar => bar.Bar > first && spot.X + ((bar.Box.X + bar.Box.Width) * DrawScale) > WidthPixels);
        // The bar before the cut one, not the box before it: a multi-bar rest has one box for all its bars.
        return (first, cutOff is null ? spot.Line.LastBar : cutOff.Bar - 1);
    }

    /// <summary>
    /// Scrolls so the cursor's bar and the staff of its track can be seen (a key can move the cursor out of view). True when the window must be
    /// drawn again: it moved, or nothing of it is drawn yet (a new size or zoom, or an undo), or the cursor's track was hidden and is shown again.
    /// </summary>
    public bool ShowCursor()
    {
        // Every route to the cursor passes here (the overview strip, Go to, Song check, Undo), so none leaves it in a hidden track.
        bool isTrackHidden = !shownTracks.Contains(Cursor.Track);
        ShowCursorTrack();
        bool isScrolled = ShowBar(Math.Min(Cursor.Bar, score.MasterBars.Count - 1));
        return isTrackHidden || isScrolled;
    }

    /// <summary><see cref="ShowCursor"/> after an action that may have moved the cursor: one that left it alone does not scroll back to it.</summary>
    public bool ShowCursorIfMoved(CursorPlace before) => Cursor.Place != before && ShowCursor();

    /// <summary>The same for a bar that need not be the cursor's (the sounding bar while the cursor is held), with the staff of the cursor's track.</summary>
    public bool ShowBar(int bar)
    {
        bool isNotDrawnYet = placed.Count == 0;
        if (isNotDrawnYet)
        {
            // Judged by where the next draw puts the lines: an undo must not move a bar that stays in view.
            EnsureWindow();
        }

        var seen = BarsSeen(isNotDrawnYet ? PlaceLines() : placed);
        bool isBarSeen = seen is { } bars && bar >= bars.First && bar <= bars.Last;
        if (!isBarSeen)
        {
            // Not ScrollToBar: its step to the next line is for the scroll bar, and here it would pass the cursor.
            FirstBar = Layout == EditorLayout.Page ? LineStartAtOrBefore(bar) : bar;
        }

        bool isStaffMoved = ShowCursorStaff(bar);
        return isStaffMoved || isNotDrawnYet || !isBarSeen;
    }

    /// <summary>Brings the staff of the cursor's track into the area when it is above or below it: its line becomes the first one and is scrolled inside.</summary>
    private bool ShowCursorStaff(int bar)
    {
        if (CursorStaffSpan(bar) is not { } staff || IsInArea(staff))
        {
            return false;
        }

        var before = (FirstBar, TopOffsetPixels);
        if (Layout == EditorLayout.Page)
        {
            FirstBar = LineStartAtOrBefore(bar);
        }

        ScrollInsideLineToStaff(bar);
        // A staff higher than the area is never wholly inside it: once its top is shown, nothing moves any more.
        return (FirstBar, TopOffsetPixels) != before;
    }

    private void ScrollInsideLineToStaff(int bar)
    {
        if (CursorStaffSpan(bar) is not { } staff || IsInArea(staff))
        {
            return;
        }

        double room = MarginPixels * PixelScale;
        // Where the staff would be with no offset. Its bottom comes into view first; a staff higher than the area shows its top.
        double top = staff.Top + TopOffsetPixels;
        double bottom = staff.Bottom + TopOffsetPixels;
        ScrollInsideLine(Math.Min(Math.Max(TopOffsetPixels, bottom + room - HeightPixels), top - room));
    }

    private bool IsInArea((double Top, double Bottom) staff) => staff.Top >= 0 && staff.Bottom <= HeightPixels;

    /// <summary>
    /// The top and bottom, in window pixels, of the cursor's track in the line that holds the bar (the staff typing goes to); null when that line or
    /// track is not drawn.
    /// </summary>
    private (double Top, double Bottom)? CursorStaffSpan(int bar)
    {
        EnsureWindow();
        var spot = PlaceLines().Find(candidate => Layout != EditorLayout.Page || (bar >= candidate.Line.FirstBar && bar <= candidate.Line.LastBar));
        var ofTrack = spot?.Line.Staves.Where(staff => (int)staff.Bar.Staff.Track.Index == Cursor.Track).ToList();
        if (spot is null || ofTrack is not { Count: > 0 })
        {
            return null;
        }

        var typedInto = ofTrack.Where(staff => (int)staff.Bar.Staff.Index == Cursor.StaffIndex && staff.Kind == Cursor.Kind).ToList();
        var boxes = (typedInto.Count > 0 ? typedInto : ofTrack).Select(staff => staff.Box).ToList();
        double scale = DrawScale;
        return (spot.Y + (boxes.Min(box => box.Y) * scale), spot.Y + (boxes.Max(box => box.Y + box.Height) * scale));
    }

    /// <summary>In the page layout, how far the last drawn lines reach to the right, in the window's pixels (a bar can be wider than a narrow area at a big zoom); 0 in the one-line layout.</summary>
    public double WidestLinePixels { get; private set; }

    /// <summary>How far the page layout is scrolled sideways, in pixels (0 = not at all).</summary>
    public double SideOffsetPixels { get; private set; }

    /// <summary>How far the page layout can be scrolled sideways: the part of the widest line past the area's right edge (0 when everything fits).</summary>
    public double SideScrollPixels => Math.Max(0, Math.Ceiling(WidestLinePixels - WidthPixels));

    /// <summary>Scrolls the page layout sideways to this offset (kept between 0 and <see cref="SideScrollPixels"/>); the next draw shows it.</summary>
    public void ScrollSideways(double offsetPixels) => SideOffsetPixels = Math.Clamp(offsetPixels, 0, SideScrollPixels);

    /// <summary>
    /// The sheet behind the music in the theme's sheet colour (white, or dark grey in dark mode): in the page layout a page from the top of the
    /// area to its bottom, as wide as the lines; the whole area in the one-line layout. Nothing when the colours give no sheet.
    /// </summary>
    private void DrawSheet(SKCanvas canvas, double left, double pageWidthPixels)
    {
        if (Colours?.Sheet is not { } sheet)
        {
            return;
        }

        using var paint = new SKPaint { Color = sheet, IsAntialias = false };
        var box = Layout == EditorLayout.Page ? SKRect.Create((float)left, 0, (float)pageWidthPixels, HeightPixels) : SKRect.Create(0, 0, WidthPixels, HeightPixels);
        canvas.DrawRect(box, paint);
    }

    /// <summary>The right edge of a line's last bar plus the sheet's inner margin, in drawing units.</summary>
    private static double RightEdgeUnits(EditorLine line) =>
        line.Bars.Select(bar => bar.Box.X + bar.Box.Width).DefaultIfEmpty(line.Width).Max() + EditorSheet.InnerMarginUnits;

    /// <summary>The window as one bitmap the size of the area, on a clear background (the window's own colour shows through).</summary>
    public SKBitmap Draw()
    {
        IsRedrawDue = false;
        if (OpenRunChanged())
        {
            // The cursor went into or out of a multi-bar rest: the bars open or close.
            Forget();
            if (showsCursorInOpenedRest)
            {
                ShowBar(Cursor.Bar);
            }
        }

        showsCursorInOpenedRest = false;
        EnsureWindow();
        var bitmap = new SKBitmap(WidthPixels, HeightPixels, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        double scale = DrawScale;
        double margin = MarginPixels * PixelScale;
        placed = PlaceLines();
        double sheetLeft = SheetLeftPixels();
        DrawSheet(canvas, sheetLeft - SideOffsetPixels, Math.Max(PageWidthUnits() * scale, WidestLinePixels - margin - sheetLeft));
        foreach (var spot in placed)
        {
            canvas.Save();
            canvas.Translate((float)spot.X, (float)spot.Y);
            canvas.Scale((float)scale);
            canvas.DrawPicture(spot.Line.Picture);
            canvas.Restore();
        }

        return bitmap;
    }

    /// <summary>The page layout's sheet sits in the middle of the area, as in Guitar Pro; the one-line layout starts at the left.</summary>
    private double SheetLeftPixels()
    {
        double margin = MarginPixels * PixelScale;
        return Layout == EditorLayout.Page ? Math.Max(margin, (WidthPixels - (PageWidthUnits() * DrawScale)) / 2) : margin;
    }

    /// <summary>Where the lines of the window go in the area (those that start inside it); also sets how far the page can be scrolled sideways.</summary>
    private List<PlacedLine> PlaceLines()
    {
        double scale = DrawScale;
        double margin = MarginPixels * PixelScale;
        double sheetLeft = SheetLeftPixels();
        var lines = page!.Lines;
        WidestLinePixels = Layout == EditorLayout.Page ? sheetLeft + margin + (lines.Select(RightEdgeUnits).DefaultIfEmpty(0).Max() * scale) : 0;
        SideOffsetPixels = Math.Clamp(SideOffsetPixels, 0, SideScrollPixels);
        double left = sheetLeft - SideOffsetPixels;
        // alphaTab draws the tuning header above the first line of every window, even mid-song: the gap is left out here.
        double firstTop = lines.Count == 0 ? 0 : lines[0].Top;
        TopOffsetPixels = Math.Clamp(TopOffsetPixels, 0, TopScrollPixels);
        var spots = new List<PlacedLine>();
        foreach (var line in lines)
        {
            double y = margin + ((line.Top - firstTop) * scale) - TopOffsetPixels;
            if (y > HeightPixels)
            {
                break;
            }

            spots.Add(new PlacedLine(line, left, y));
        }

        return spots;
    }

    /// <summary>Puts the cursor on the unsure note of the mark (the string or pitch too), so the music and the side panel show it. Nothing moves when the note is not in the song.</summary>
    public void GoToMark(NoteMark mark)
    {
        var note = AudioReview.FindNote(score, mark);
        if (note is null)
        {
            return;
        }

        Selection.Clear();
        // The cursor finds the beat in its active voice, so that voice has to be the note's.
        Cursor.SetVoice((int)note.Beat.Voice.Index + 1);
        Cursor.MoveTo(note.Beat, null, note.IsStringed ? (int)note.String : null, EditorCursor.SoundOf(note));
    }

    private AudioReview? StartReview(AudioCheck? check) =>
        check is null || check.Checked || check.UnsureNotes.Count == 0 ? null : new AudioReview(score, History, check.UnsureNotes);

    /// <summary>
    /// The piano roll's keeper of the song (SS-PR-S1-22), set by the window once the roll shows; null while there is none. Every change of the song made here
    /// (<see cref="Apply"/>, <see cref="Undo"/>, <see cref="Redo"/>, <see cref="Withdraw"/>) runs through <see cref="RollSync.Run"/>, so the roll reads only the
    /// changed bars and learns where bars came or went.
    /// </summary>
    public RollSync? RollSync { get; set; }

    /// <summary>Raised after a change that put bars into the song or took them out (only while <see cref="RollSync"/> is set): the roll's time selection and loop follow the music.</summary>
    public event Action<RollBarChange>? BarsChanged;

    // ----- The loop of bars (SS-ED4-LOOP-CORE): one loop for the score and the roll, for this open song only, never saved -----

    private const string NoLoopToClear = "There is no loop to clear.";

    /// <summary>The loop set with "Loop these bars" or on the roll's ruler, in written ticks; null when none is set. It is not saved with the song.</summary>
    public RollTimeRange? Loop { get; private set; }

    /// <summary>Raised when the loop was set, moved or cleared, so the score's band, the roll's flags and a loop that plays follow it.</summary>
    public event Action? LoopChanged;

    /// <summary>Makes this the loop (null clears it). Nothing happens, and nothing is raised, when it is the loop already.</summary>
    public void SetLoop(RollTimeRange? range)
    {
        var normal = range?.Normalized();
        if (normal == Loop)
        {
            return;
        }

        Loop = normal;
        LoopChanged?.Invoke();
    }

    /// <summary>Set by the window: puts its switch Loop on or off; true when that changed it.</summary>
    public Func<bool, bool> SwitchLoop { get; set; } = _ => false;

    /// <summary>
    /// "Loop these bars", "Loop selection" and "Clear the loop": the loop and the switch Loop change together. The switch goes first, so a play
    /// starts again once; a switch that moved is told even when the loop is the same.
    /// </summary>
    public void SetLoopAndSwitch(RollTimeRange? range, bool isOn)
    {
        bool isSwitched = SwitchLoop(isOn);
        var normal = range?.Normalized();
        if (normal == Loop && !isSwitched)
        {
            return;
        }

        Loop = normal;
        LoopChanged?.Invoke();
    }

    /// <summary>Bars were put in or taken out, or got another length: the loop stays on the same music.</summary>
    private void KeepLoop(RollBarChange change) => SetLoop(RollSync.KeepTimeRange(Loop, change));

    /// <summary>A change with no piano roll to follow it: the loop is kept on its music by the same rule as with the roll (<see cref="KeepLoop"/>).</summary>
    private EditResult RunKeepingLoop(Func<EditResult> change)
    {
        if (Loop is null)
        {
            return change();
        }

        var barsBefore = score.MasterBars.ToList();
        var timeBefore = RollTimeMap.From(score);
        var result = change();
        if (RollSync.BarChangeOf(barsBefore, score, timeBefore) is { } barChange)
        {
            KeepLoop(barChange);
        }

        return result;
    }

    /// <summary>"Loop these bars": the bars of the selection from its first to its last, else the cursor's bar, are the loop. No undo step: the song does not change.</summary>
    public EditResult LoopTheseBars()
    {
        var time = RollTimeMap.From(score);
        var selectedBars = Selection.Items.Select(item => item.Position.Bar).ToList();
        int cursorBar = Math.Min(Cursor.Bar, score.MasterBars.Count - 1);
        int first = selectedBars.Count > 0 ? selectedBars.Min() : cursorBar;
        int last = selectedBars.Count > 0 ? selectedBars.Max() : cursorBar;
        if (RollLoopRules.Bars(time, first, last) is not { } range)
        {
            return EditResult.Refused("There are no bars to loop.");
        }

        SetLoopAndSwitch(range, isOn: true);
        return EditResult.Done([]);
    }

    /// <summary>"Clear the loop": the loop is taken away. Refused with a plain sentence when there is none.</summary>
    public EditResult ClearTheLoop()
    {
        if (Loop is null)
        {
            return EditResult.Refused(NoLoopToClear);
        }

        SetLoopAndSwitch(null, isOn: false);
        return EditResult.Done([]);
    }

    /// <summary>True while an audio file plays along with the song; the window says how to find out.</summary>
    public Func<bool> HasAddedAudio { get; set; } = () => false;

    /// <summary>Applies the edit; the lines it changed are drawn again at once (the next <see cref="Draw"/> shows them).</summary>
    public EditResult Apply(IEditCommand command)
    {
        if (command is RollChangeCommand change)
        {
            change.Remembered ??= RollLoudness.For(change.TrackIndex, change.VoiceIndex);
        }

        var result = RunSynced(() => ApplyKeepingPlaces(StretchChoice.Ready(History, command)));
        return result.Success ? result with { Message = BackingAudioText.AfterEdit(result.Message, command, HasAddedAudio()) } : result;
    }

    /// <summary>Runs a change through the roll's keeper; a change inside a change (a tool that applies several edits) is part of the outer one.</summary>
    private EditResult RunSynced(Func<EditResult> change)
    {
        if (isSyncing)
        {
            return change();
        }

        isSyncing = true;
        try
        {
            if (RollSync is not { } sync)
            {
                return RunKeepingLoop(change);
            }

            var result = sync.Run(change);
            if (sync.LastBarChange is { } barChange)
            {
                KeepLoop(barChange);
                BarsChanged?.Invoke(barChange);
            }

            return result;
        }
        finally
        {
            isSyncing = false;
        }
    }

    /// <summary>
    /// The song changed and nobody else has heard of it yet: a playing song stops at once and draws the overlay, so the cursor and the
    /// selection must point into the song already. <see cref="Finish"/> does the rest of the work afterwards.
    /// </summary>
    private void BringInLine()
    {
        // The history also reports a save, which changes no music.
        if (History.SongRevision == revisionInLine)
        {
            return;
        }

        revisionInLine = History.SongRevision;
        Cursor.Refresh();
        Selection.Refresh(score);
        if (score.Tracks.Count < knownTracks.Count)
        {
            // The drawn lines and the bar marks still show the track that left the song.
            LengthProblems = BarRules.FindLengthProblems(score);
            Forget();
        }
    }

    /// <summary>Takes a result of the history (an edit, or a typed entry) into the window: the changed lines are drawn again, the cursor and selection are kept valid.</summary>
    public EditResult Finish(EditResult result)
    {
        if (result.Success)
        {
            KeepShownTracksWithTheirTracks();
            NoteChanged(result.ChangedBars);
            Cursor.Refresh();
            Selection.Refresh(score);
            LengthProblems = BarRules.FindLengthProblems(score);
        }

        return result;
    }

    /// <summary>Takes back the last change. An undo does not name its bars, so the whole window is drawn again.</summary>
    public EditResult Undo() => TakingBack(UndoKeepingSelection);

    /// <summary>Takes back the last changes and forgets them (<see cref="EditHistory.Withdraw"/>); the whole window is drawn again.</summary>
    public EditResult Withdraw(int steps) => TakingBack(() => KeepingSelection(() => FinishWholeSong(History.Withdraw(steps))));

    /// <summary>Makes the last undone change again; the whole window is drawn again.</summary>
    public EditResult Redo() => TakingBack(RedoKeepingPlaces);

    // A sentence that waits belongs to the change that is taken back or made again now; the step adds its own after this.
    private EditResult TakingBack(Func<EditResult> change)
    {
        partNotes.Clear();
        return RunSynced(change);
    }

    /// <summary>True while no piano roll shows; the window says so. The roll keeps its chosen notes after an Undo or Redo.</summary>
    public Func<bool> ShowsScoreAlone { get; set; } = () => true;

    /// <summary>
    /// After the person paused the music: a selection at one place only (a clicked note or rest) is let go when the cursor is somewhere else,
    /// so the next key works there; a marked passage stays. Not for Hear in a window, which writes on the selection afterwards.
    /// </summary>
    public void LetGoOfOneBeatElsewhere()
    {
        var places = Selection.Items.Select(item => PlaceOf(Selection.Find(score, item.Position))).Distinct().ToList();
        if (places.Count == 1 && places[0] != PlaceOf(Cursor.CurrentBeat))
        {
            Selection.Clear();
        }
    }

    /// <summary>
    /// Undo and Redo moved the cursor to the place of the change: a note clicked somewhere else is let go, as after a pause.
    /// True when that emptied the selection.
    /// </summary>
    private bool LetGoOfOneBeatOffTheChange()
    {
        if (Selection.IsEmpty || !ShowsScoreAlone())
        {
            return false;
        }

        LetGoOfOneBeatElsewhere();
        return Selection.IsEmpty;
    }

    /// <summary>
    /// The person chose the voice to write in. A selection of one beat of another voice (a clicked note) is let go, so the next key does not change
    /// that voice; a passage over more beats stays.
    /// </summary>
    public EditResult ChooseVoice(int voiceNumber)
    {
        var result = Cursor.SetVoice(voiceNumber);
        var places = Selection.Items.Select(item => item.Position).Distinct().ToList();
        if (result.Success && places.Count == 1 && places[0].Voice != Cursor.ActiveVoice)
        {
            Selection.Clear();
        }

        return result;
    }

    /// <summary>The track, bar and start in the bar of a beat.</summary>
    private static (int Track, int Bar, double Start)? PlaceOf(Beat? beat) =>
        beat is null ? null : ((int)beat.Voice.Bar.Staff.Track.Index, (int)beat.Voice.Bar.Index, beat.DisplayStart);

    /// <summary>The change, with the selection on the same notes and beats afterwards (<see cref="KeptSelection"/>).</summary>
    private EditResult KeepingSelection(Func<EditResult> change)
    {
        var kept = KeptSelection.Capture(score, Selection);
        var result = change();
        if (result.Success)
        {
            kept.Restore(Selection);
        }

        return result;
    }

    /// <summary>An edit: the cursor stays with its track and the selection on its notes, and the step keeps the selection from before it.</summary>
    private EditResult ApplyKeepingPlaces(IEditCommand command)
    {
        var place = Cursor.Place;
        var cursorTrack = score.Tracks.ElementAtOrDefault(place.Track);
        var moment = Cursor.Moment();
        var selectedBefore = Selection.Items;
        var anchorBefore = Selection.Anchor;
        var result = KeepingSelection(() => DoAndFinish(command));
        if (result.Success)
        {
            StayWithTrack(cursorTrack, place);
            Cursor.ReturnTo(moment);
            // The history may keep the command inside a step of its own, and Undo asks for that one.
            var written = (command as IRollEditCommand)?.Placed;
            History.StepSelections.Remember(History.LastCommand!, selectedBefore, anchorBefore, Selection.Items, written);
        }
        else if (command is ReplaceLastStepCommand replaced)
        {
            // The press before was taken back and made again: the same music, in new beats and notes.
            NoteChanged(replaced.TakenBackBars);
            Cursor.Refresh();
            Selection.Refresh(score);
        }

        return result;
    }

    private EditResult DoAndFinish(IEditCommand command)
    {
        var result = History.Do(command);
        if (command is ReplaceLastStepCommand { IsStretchChoice: true })
        {
            // The choice before was taken back, which can change the number of bars: the window is drawn anew, as after an undo.
            Forget();
        }

        return Finish(result);
    }

    /// <summary>As an edit; the cursor goes to the track that was at the place of the first run, wherever the redone change puts it.</summary>
    private EditResult RedoKeepingPlaces()
    {
        var place = History.NextRedoPlace;
        var cursorTrack = place is null ? null : score.Tracks.ElementAtOrDefault(place.Track);
        var selectedBefore = Selection.Items;
        var anchorBefore = Selection.Anchor;
        var rollStep = History.StepSelections.OfRollStep(History.NextRedoCommand);
        List<TimedSelection.Timed> byTime = rollStep is null ? [] : TimedSelection.Capture(score, selectedBefore);
        var moment = place is null ? null : Cursor.MomentOf(place);
        var result = KeepingSelection(() => FinishWholeSong(History.Redo()));
        if (result.Success)
        {
            StayWithTrack(cursorTrack, place);
            Cursor.ReturnTo(moment);
            if (rollStep is not null)
            {
                SelectAfterRollStep(SameItems(selectedBefore, Selection.WithinEditedVoice(rollStep.Before)), rollStep.Written!, null, byTime);
                return result;
            }

            // The notes the change worked on stay selected; only notes picked somewhere else are let go.
            bool isOnItsSelection = History.StepSelections.StartedFrom(History.LastCommand!, selectedBefore);
            if (!isOnItsSelection && LetGoOfOneBeatOffTheChange())
            {
                // A later Undo must not pick the let-go note again.
                selectedBefore = [];
            }

            History.StepSelections.Remember(History.LastCommand!, selectedBefore, anchorBefore, Selection.Items);
        }

        return result;
    }

    private EditResult UndoKeepingSelection()
    {
        var command = History.LastCommand;
        var selectedAtUndo = Selection.Items;
        int barsBefore = score.MasterBars.Count;
        var rollStep = History.StepSelections.OfRollStep(command);
        // Read before the song changes: what was picked since the step is found again by its time.
        List<TimedSelection.Timed> byTime = rollStep is null ? [] : TimedSelection.Capture(score, selectedAtUndo);
        var result = KeepingSelection(() => FinishWholeSong(History.Undo()));
        if (!result.Success)
        {
            return result;
        }

        if (rollStep is not null)
        {
            // The song is exactly as before the step, so each item from then names its own note again.
            SelectAfterRollStep(SameItems(selectedAtUndo, Selection.WithinEditedVoice(rollStep.Written!)), rollStep.Before, rollStep.Anchor, byTime);
            return result;
        }

        // Bars put in or taken out move the music: there the selection only follows its notes, so a note of a deleted bar stays unselected.
        bool isItsSelection = command is not null && (score.MasterBars.Count == barsBefore
            ? History.StepSelections.PutBack(command, selectedAtUndo, Selection, score)
            : History.StepSelections.LeftAs(command, selectedAtUndo));
        if (!isItsSelection)
        {
            LetGoOfOneBeatOffTheChange();
        }

        return result;
    }

    /// <summary>
    /// After the undo or redo of a step of the roll: with the step's own notes still selected, the ones of the other side of the step are selected; else
    /// what was picked since stays on the same time, pitch and string.
    /// </summary>
    private void SelectAfterRollStep(bool isItsSelection, IReadOnlyList<SelectedItem> itsNotes, BeatPosition? anchor, List<TimedSelection.Timed> byTime)
    {
        Selection.Restore(isItsSelection ? itsNotes : TimedSelection.Find(score, byTime), anchor);
        Selection.Refresh(score);
        Selection.LetGoOfOtherVoices(score);
        if (!isItsSelection)
        {
            LetGoOfOneBeatOffTheChange();
        }
    }

    private static bool SameItems(IReadOnlyList<SelectedItem> first, IReadOnlyList<SelectedItem> second) => first.ToHashSet().SetEquals(second);

    /// <summary>
    /// After a change that moved the cursor's track in the list: the cursor goes with it. A deleted track leaves the cursor at its place, or in the nearest
    /// shown track when the one at its place is hidden.
    /// </summary>
    private void StayWithTrack(Track? track, CursorPlace? place)
    {
        int index = track is null ? -1 : score.Tracks.IndexOf(track);
        bool isTrackGone = track is not null && index < 0;
        if (isTrackGone && !shownTracks.Contains(Cursor.Track))
        {
            Cursor.GoToTrack(shownTracks.MinBy(shown => Math.Abs(shown - Cursor.Track)));
            return;
        }

        if (place is not null && index >= 0 && index != place.Track)
        {
            Cursor.Restore(place with { Track = index });
        }
    }

    /// <summary>Draws the whole window again after an edit (lines may break differently). False when nothing was waiting.</summary>
    public bool Settle()
    {
        if (!needsSettle || page is null)
        {
            return false;
        }

        needsSettle = false;
        DrawSafely(() => page.DrawWindow(FirstBar, WindowBars()));
        return true;
    }

    /// <summary>The staff below the capo text at this point of the line: the text stands above its staff, so on none. Null away from a capo text.</summary>
    private static StaffSpot? StaffUnderCapo(EditorLine line, double lineX, double lineY) =>
        line.Fields.FirstOrDefault(field => field.Kind == FieldKind.Capo && field.Box.Contains(lineX, lineY)) is { } capo
            ? line.Staves.Where(staff => staff.Box.Y >= capo.Box.Y + capo.Box.Height).MinBy(staff => staff.Box.Y)
            : null;

    /// <summary>The track whose staff is at the point of the last drawn bitmap, or null when the point is not on a staff.</summary>
    public int? TrackAt(double x, double y)
    {
        double scale = DrawScale;
        foreach (var spot in placed)
        {
            double lineX = (x - spot.X) / scale;
            double lineY = (y - spot.Y) / scale;
            var staff = spot.Line.Staves.FirstOrDefault(candidate => candidate.Box.Contains(lineX, lineY)) ?? StaffUnderCapo(spot.Line, lineX, lineY);
            if (staff is not null)
            {
                return (int)staff.Bar.Staff.Track.Index;
            }
        }

        return null;
    }

    /// <summary>What is under the point of the last drawn bitmap (a note head, or an empty string or staff pitch), or null.</summary>
    public Hit? HitAt(double x, double y)
    {
        double scale = DrawScale;
        var spot = placed.FirstOrDefault(candidate => y >= candidate.Y && y < candidate.Y + (candidate.Line.Height * scale));
        return spot is null ? null : HitTest.Find(spot.Line, x - spot.X, y - spot.Y, scale, Cursor.ActiveVoice, EditOneVoice);
    }

    /// <summary>The words for a point on a drum staff: the piece drawn there or the piece of the hit under it, with its MIDI number ("Snare, MIDI 38"); "" anywhere else.</summary>
    public string DrumTipAt(double x, double y)
    {
        if (!shownTracks.Any(track => Score.Tracks[track].Staves[0].IsPercussion) || HitAt(x, y) is not { } hit)
        {
            return "";
        }

        var staff = hit.Beat.Voice.Bar.Staff;
        int? sound = hit.Note is { } note ? MusicReader.SoundingPitch(note) : hit.Pitch;
        return staff.IsPercussion && sound is { } found ? $"{DrumKit.NameOf(staff, found)}, MIDI {found}" : "";
    }

    /// <summary>The mark (tempo, time or key signature, tuning, capo, repeat dots) at the point of the last drawn bitmap, or null.</summary>
    public FieldHit? FieldAt(double x, double y)
    {
        double scale = DrawScale;
        return placed.Select(spot => HitTest.FindField(spot.Line, (x - spot.X) / scale, (y - spot.Y) / scale)).FirstOrDefault(found => found is not null);
    }

    public void Dispose() => Forget();

    /// <summary>The song changed under the window: everything is drawn again, and an undo or redo puts the cursor where the change was.</summary>
    private EditResult FinishWholeSong(EditResult result)
    {
        Forget();
        var finished = Finish(result);
        if (finished.Success && History.LastMovedPlace is { } place)
        {
            Cursor.Restore(place);
        }

        return finished;
    }

    private void NoteChanged(IReadOnlyList<int> bars)
    {
        // An edit can change where the lines after it break; the lines before it stay as they are.
        // (An undo or redo names no bars; it has already fixed the line breaks anew from the window's start.)
        if (bars.Count > 0)
        {
            int firstChanged = bars.Min();
            lineStarts.RemoveAll(start => start > firstChanged);
            if (lineStarts.Count == 0)
            {
                lineStarts.Add(0);
            }
        }

        if (page is null)
        {
            return;
        }

        bars.ToList().ForEach(page.MarkChanged);
        if (IsScoreHidden)
        {
            // The next draw makes the whole window again, with the marked lines.
            windowStart = -1;
            return;
        }

        if (windowStart != FirstBar)
        {
            // The window is drawn again for its new start by the next draw, which also takes the marked lines.
            return;
        }

        if (page.Lines.Count > 0 && bars.Any(bar => bar > page.Lines[^1].LastBar))
        {
            // A bar after the drawn window (typing or Insert bar after at the end of the song) is in no line to redraw: the next draw makes the whole window again, so it shows.
            windowStart = -1;
            return;
        }

        var changedLines = page.Lines.Where(line => bars.Any(bar => bar >= line.FirstBar && bar <= line.LastBar)).ToList();
        needsSettle = true;
        if (changedLines.Count > MostLinesRedrawnAtOnce)
        {
            Settle();
            return;
        }

        DrawSafely(() => changedLines.ForEach(line => page.RedrawChangedLine(line.FirstBar)));
    }

    /// <summary>
    /// Draws; when alphaTab cannot draw these bars the window shows nothing, <see cref="DrawProblem"/> says so, and the
    /// problem is logged once per song (never again for every scroll step).
    /// </summary>
    private void DrawSafely(Action draw)
    {
        try
        {
            draw();
            DrawProblem = "";
        }
        catch (InvalidDataException problem)
        {
            page!.ShowNothing();
            DrawProblem = NotDrawn;
            if (!problemLogged)
            {
                problemLogged = true;
                CrashLog.Write(problem, "editor, drawing bars");
            }
        }
    }

    /// <summary>
    /// The page width in drawing units: Guitar Pro's sheet, or the area's width when the area is narrower (the bars then wrap sooner).
    /// The one-line layout draws as long as the bars need; this width only sets its first piece.
    /// </summary>
    private double PageWidthUnits()
    {
        double areaUnits = (WidthPixels - (2 * MarginPixels * PixelScale)) / DrawScale;
        return Layout == EditorLayout.Page ? Math.Min(EditorSheet.WidthUnits, areaUnits) : areaUnits;
    }

    private EditorPage EnsurePage()
    {
        if (page is null)
        {
            page = new EditorPage(score, shownTracks.Where(track => track < score.Tracks.Count), Layout, PageWidthUnits(), HideEmptyStaves, Colours, History.ReadGate, ColourVoices,
                EditOneVoice ? Cursor.ActiveVoice : null, HideEmptyRests, MultiBarRests ? () => KeepsRestsClosed ? NoBar : Cursor.Bar : null, ConcertPitch);
            openRunDrawn = OpenRunStart();
            windowStart = -1;
        }

        return page;
    }

    /// <summary>How often bars were drawn only to find where lines start (tests count it: a far jump must not draw the song up to there).</summary>
    internal int LineProbes { get; private set; }

    /// <summary>
    /// The first bar of the line that holds this bar, in the line breaks of the whole song (found by drawing forward from the last known line start, then
    /// remembered). Far from the known starts the line breaks are fixed anew at the bar.
    /// </summary>
    private int LineStartAtOrBefore(int bar)
    {
        if (bar < lineStarts[0])
        {
            return LineStartAbove(bar);
        }

        if (lineStarts.BinarySearch(bar) >= 0)
        {
            return bar;
        }

        var drawing = EnsurePage();
        if (bar - lineStarts[^1] > FarDrawings * drawing.BarsPerStep)
        {
            return FixLineStartsAt(bar);
        }

        while (lineStarts[^1] <= bar)
        {
            bool? foundNewLines = AddLineStartsAfter(drawing, lineStarts[^1]);
            if (foundNewLines is null)
            {
                // These bars cannot be drawn: the window starts exactly there and shows the problem sentence, as before.
                return bar;
            }

            if (foundNewLines == false)
            {
                break;
            }
        }

        return lineStarts.Last(start => start <= bar);
    }

    /// <summary>
    /// Above the place the line breaks were last fixed at. One line up is found by drawing from a little before it (so the lines below may break anew by a
    /// bar or two); anything higher starts a new fixed place at the bar.
    /// </summary>
    private int LineStartAbove(int bar)
    {
        if (bar < lineStarts[0] - 1)
        {
            return FixLineStartsAt(bar);
        }

        var drawing = EnsurePage();
        int from = StartOfRest(Math.Max(0, StartOfRest(bar) - (drawing.BarsPerStep / 2)));
        FixLineStartsAt(from);
        if (AddLineStartsAfter(drawing, from) is null)
        {
            return FixLineStartsAt(bar);
        }

        return lineStarts.Last(start => start <= bar);
    }

    /// <summary>The first bar of the multi-bar rest drawn as one number that holds the bar, or the bar itself: no line starts inside such a rest.</summary>
    private int StartOfRest(int bar) => EnsurePage().JoinedRestAt(bar)?.First ?? bar;

    private int FixLineStartsAt(int bar)
    {
        lineStarts.Clear();
        lineStarts.Add(bar);
        return bar;
    }

    /// <summary>Draws forward from a known line start and remembers the starts of the lines after it; true when new lines were found, false at the end of the song, null when the bars cannot be drawn.</summary>
    private bool? AddLineStartsAfter(EditorPage drawing, int knownStart)
    {
        List<(int First, int Last)> probed;
        LineProbes++;
        try
        {
            probed = drawing.ProbeLines(knownStart);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        int before = lineStarts.Count;
        int lastKnown = lineStarts[^1];
        lineStarts.AddRange(probed.Where(line => line.First > lastKnown).Select(line => line.First));
        bool isCutShort = lineStarts.Count == before && probed.Count > 0 && probed[^1].Last + 1 < score.MasterBars.Count;
        if (isCutShort)
        {
            // One line longer than the whole window: its end is where the next window starts.
            lineStarts.Add(probed[^1].Last + 1);
        }

        return lineStarts.Count > before;
    }

    private void EnsureWindow()
    {
        int restStart = StartOfRest(FirstBar);
        if (restStart < FirstBar)
        {
            // The rest was open bar by bar and closed, or a bar inside it was asked for: its number is right only from its first bar.
            FirstBar = FixLineStartsAt(restStart);
        }

        ScrollToBar(FirstBar);
        var drawing = EnsurePage();
        if (windowStart != FirstBar)
        {
            DrawSafely(() => drawing.DrawWindow(FirstBar, WindowBars()));
            windowStart = FirstBar;
            needsSettle = false;
        }
    }

    /// <summary>Zoomed out, more bars fit the area, so the window holds more of them.</summary>
    private int WindowBars() => (int)Math.Ceiling(page!.BarsPerStep / Zoom);

    /// <summary>Drops the drawn lines, so the next draw makes them again with the new settings.</summary>
    private void Forget()
    {
        page?.Dispose();
        page = null;
        windowStart = -1;
        needsSettle = false;
        placed = [];
        // A new size, zoom, track choice or undo draws the lines again: the line breaks are fixed anew from the window's own start
        // (finding them from bar 1 on every undo or zoom step took 200 ms on a 300-bar song).
        lineStarts.Clear();
        lineStarts.Add(FirstBar);
    }
}
