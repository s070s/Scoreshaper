using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

using GuitarProWizard.Core.Music;

/// <summary>What changes at a bar compared with the bar before it (the strip draws a small mark for each).</summary>
[Flags]
public enum OverviewMarks
{
    None = 0,
    Key = 1,
    Time = 2,
    Tempo = 4,

    /// <summary>The bar has a section marker (a letter, a name, or a Segno, Coda, Fine or Double Coda sign).</summary>
    Section = 8,

    /// <summary>The bar has a jump (D.C., D.S., To Coda).</summary>
    Jump = 16,
}

/// <summary>One cell of the overview: a track (row) and a bar (column), both 0-based.</summary>
public readonly record struct OverviewCell(int Track, int Bar);

/// <summary>A key step on the strip: one bar back or on, the first or last bar, the track above or below.</summary>
public enum OverviewMove
{
    PreviousBar,
    NextBar,
    FirstBar,
    LastBar,
    TrackAbove,
    TrackBelow,
}

/// <summary>A run of neighbouring bars (ends included), so the strip draws one rectangle for many cells.</summary>
public readonly record struct BarRun(int FirstBar, int LastBar);

/// <summary>
/// The model of the overview strip (VIE-008, EDT-006): one row per track, one cell per bar, filled when the bar has
/// notes, with marks where the key, the time signature or the tempo changes. A click or drag on the strip moves the
/// cursor and selects bars through the screen's own <see cref="EditorCursor"/> and <see cref="Selection"/>. The window
/// only draws what this class says. Call <see cref="Rebuild"/> after every edit and <see cref="RefreshSelection"/> after
/// every move of the cursor or the selection.
/// </summary>
public sealed class SongOverview(EditorScreen screen)
{
    /// <summary>The strip's top band, where the change marks are drawn, one thin lane for each kind (device-independent units).</summary>
    public const double MarkRowHeight = 10;

    /// <summary>The band under the marks that holds the marker names; it is there only while the song has a marker.</summary>
    public const double LabelRowHeight = 10;

    private const double WantedRowHeight = 8;
    private const double SmallestRowHeight = 2;
    private const double MostHeight = 140;

    private bool[][] filled = [];
    private bool[][] selected = [];
    private OverviewMarks[] marks = [];
    private List<(int Bar, string Text)> labels = [];
    private OverviewCell? anchor;
    // With Add or Subtract on the Select switch: the selection from before the press, which each step of a drag joins anew.
    private IReadOnlyList<SelectedItem> selectedAtPress = [];
    private BeatPosition? anchorAtPress;

    // The choice from before the press, which only Cancel reads: a press with New on the Select switch empties the choice.
    private IReadOnlyList<SelectedItem> selectedBefore = [];
    private BeatPosition? anchorBefore;
    private bool wasPressedInBand;
    private int builtRevision = -1;

    public int TrackCount { get; private set; }

    public int BarCount { get; private set; }

    /// <summary>The height of one track row: 8 units, less when many tracks would make the strip taller than 140.</summary>
    public double RowHeight => TrackCount == 0 ? WantedRowHeight : Math.Clamp((MostHeight - TopHeight) / TrackCount, SmallestRowHeight, WantedRowHeight);

    /// <summary>The band above the track rows: the marks, and the marker names when the song has markers.</summary>
    public double TopHeight => MarkRowHeight + (labels.Count > 0 ? LabelRowHeight : 0);

    public double Height => TopHeight + (TrackCount * RowHeight);

    /// <summary>The name written at each bar that has a marker (letter and name), in song order.</summary>
    public IReadOnlyList<(int Bar, string Text)> Labels => labels;

    /// <summary>The bar the cursor is in (the last bar when the cursor is at the end), 0-based.</summary>
    public int CursorBar => Math.Min(screen.Cursor.Bar, Math.Max(0, BarCount - 1));

    public int CursorTrack => screen.Cursor.Track;

    /// <summary>Reads the song again: which bars have notes, and where the key, time and tempo change.</summary>
    public void Rebuild()
    {
        var score = screen.Score;
        TrackCount = score.Tracks.Count;
        BarCount = score.MasterBars.Count;
        filled = score.Tracks.Select(track => Enumerable.Range(0, BarCount).Select(bar => HasNotes(track, bar)).ToArray()).ToArray();
        marks = MarksOf(score);
        labels = [.. score.MasterBars.Select(masterBar => (Bar: (int)masterBar.Index, Marker: SectionMarker.Of(masterBar)))
            .Where(entry => entry.Marker.HasSection).Select(entry => (entry.Bar, entry.Marker.Title))];
        builtRevision = screen.History.SongRevision;
        RefreshSelection();
    }

    /// <summary>
    /// <see cref="Rebuild"/> only when the song changed since it was last read (an edit, undo or redo), so a move of the cursor does not read all
    /// the cells again. The selection is not read here: <see cref="RefreshSelection"/> does that.
    /// </summary>
    public void RebuildIfSongChanged()
    {
        bool isUpToDate = builtRevision == screen.History.SongRevision
            && TrackCount == screen.Score.Tracks.Count && BarCount == screen.Score.MasterBars.Count;
        if (!isUpToDate)
        {
            Rebuild();
        }
    }

    /// <summary>Reads the selection again, for the selected cells.</summary>
    public void RefreshSelection()
    {
        selected = Enumerable.Range(0, TrackCount).Select(_ => new bool[BarCount]).ToArray();
        foreach (var position in screen.Selection.Items.Select(item => item.Position))
        {
            if (position.Track < TrackCount && position.Bar < BarCount)
            {
                selected[position.Track][position.Bar] = true;
            }
        }
    }

    /// <summary>How many cells (track and bar) hold a selected beat or note.</summary>
    public int SelectedCells => selected.Sum(row => row.Count(isSelected => isSelected));

    public bool IsFilled(int track, int bar) => filled[track][bar];

    public OverviewMarks MarksAt(int bar) => marks[bar];

    public IReadOnlyList<BarRun> FilledRuns(int track) => RunsOf(filled[track]);

    /// <summary>The number (0 to 7) of the colour the person gave the track's row, or null for the usual colour (<see cref="TrackColours"/>).</summary>
    public int? ColourOf(int track) => track < screen.Score.Tracks.Count ? TrackColours.Of(screen.Score.Tracks[track]) : null;

    public IReadOnlyList<BarRun> SelectedRuns(int track) => RunsOf(selected[track]);

    /// <summary>The bars with this kind of change (for drawing one lane of marks).</summary>
    public IEnumerable<int> BarsWith(OverviewMarks kind) => Enumerable.Range(0, BarCount).Where(bar => marks[bar].HasFlag(kind));

    /// <summary>The cell under a point of a strip <paramref name="width"/> wide; a point outside the strip gives the nearest cell (a drag can leave it). Null when the song has no cell.</summary>
    public OverviewCell? CellAt(double x, double y, double width)
    {
        if (BarCount == 0 || TrackCount == 0 || width <= 0)
        {
            return null;
        }

        int bar = Math.Clamp((int)Math.Floor(x / width * BarCount), 0, BarCount - 1);
        int track = Math.Clamp((int)Math.Floor((y - TopHeight) / RowHeight), 0, TrackCount - 1);
        return new OverviewCell(track, bar);
    }

    /// <summary>
    /// The cell a click, a tooltip or a menu at the point means. The band above the rows (the marks and section names) belongs to no track,
    /// so there it is the bar under the point and the cursor's own track.
    /// </summary>
    public OverviewCell? ClickCellAt(double x, double y, double width)
    {
        if (CellAt(x, y, width) is not { } cell)
        {
            return null;
        }

        return y < TopHeight ? cell with { Track = CursorTrack } : cell;
    }

    /// <summary>The top of a track's row.</summary>
    public double RowTop(int track) => TopHeight + (track * RowHeight);

    /// <summary>The tooltip of the cell under the point: the track, the bar and its changes.</summary>
    public string TipAt(double x, double y, double width)
    {
        if (ClickCellAt(x, y, width) is not { } cell)
        {
            return "";
        }

        var changes = new[] { OverviewMarks.Key, OverviewMarks.Time, OverviewMarks.Tempo }.Where(kind => marks[cell.Bar].HasFlag(kind)).Select(kind => $"{kind.ToString().ToLowerInvariant()} change").ToList();
        if (labels.FirstOrDefault(label => label.Bar == cell.Bar).Text is { Length: > 0 } section)
        {
            changes.Add($"section {section}");
        }

        // The signs have a mark on the strip too, so the tip names them.
        changes.AddRange(SectionMarker.Of(screen.Score.MasterBars[cell.Bar]).SignWords);

        if (marks[cell.Bar].HasFlag(OverviewMarks.Jump))
        {
            changes.Add("jump");
        }

        string tip = y < TopHeight ? $"Bar {cell.Bar + 1}" : $"{ShownTrackNames.Of(screen.Score.Tracks[cell.Track])}, bar {cell.Bar + 1}";
        return changes.Count > 0 ? $"{tip} ({string.Join(", ", changes)})" : tip;
    }

    /// <summary>
    /// A double-click: the cursor goes to the bar and track under the point (as a click does) and the Section window should open for that bar.
    /// Null when the point is on no cell.
    /// </summary>
    public EditorAction? DoubleClick(double x, double y, double width) => Press(x, y, width) ? EditorAction.Section : null;

    /// <summary>
    /// A click: the cursor goes to the start of the bar in that track, and with New on the Select switch the selection ends. The drag that may follow starts here.
    /// </summary>
    public bool Press(double x, double y, double width)
    {
        if (ClickCellAt(x, y, width) is not { } cell)
        {
            return false;
        }

        anchor = cell;
        wasPressedInBand = y < TopHeight;
        selectedBefore = [.. screen.Selection.Items];
        anchorBefore = screen.Selection.Anchor;
        if (screen.Selection.Mode == SelectionMode.New)
        {
            screen.Selection.Clear();
        }

        selectedAtPress = [.. screen.Selection.Items];
        anchorAtPress = screen.Selection.Anchor;
        screen.Cursor.GoToBar(cell.Bar, cell.Track);
        RefreshSelection();
        return true;
    }

    /// <summary>A key on the strip: the cursor goes one bar back or on, to the first or last bar, or to the track above or below, and the selection ends (as after a click). False when the song has no cell.</summary>
    public bool Move(OverviewMove move)
    {
        if (BarCount == 0 || TrackCount == 0)
        {
            return false;
        }

        int bar = move switch
        {
            OverviewMove.PreviousBar => CursorBar - 1,
            OverviewMove.NextBar => CursorBar + 1,
            OverviewMove.FirstBar => 0,
            OverviewMove.LastBar => BarCount - 1,
            _ => CursorBar,
        };
        int track = move switch
        {
            OverviewMove.TrackAbove => CursorTrack - 1,
            OverviewMove.TrackBelow => CursorTrack + 1,
            _ => CursorTrack,
        };
        screen.Selection.Clear();
        screen.Cursor.GoToBar(bar, track);
        RefreshSelection();
        return true;
    }

    /// <summary>The pointer moved with the button down: the bars from the press to here, across the tracks between, are selected.</summary>
    public void Drag(double x, double y, double width)
    {
        if (anchor is not { } start || CellAt(x, y, width) is not { } cell)
        {
            return;
        }

        // A drag along the section names stays in the track of the press; one that began in a row may still reach track 1 from above.
        if (wasPressedInBand && y < TopHeight)
        {
            cell = cell with { Track = start.Track };
        }

        screen.Selection.Restore(selectedAtPress, anchorAtPress);
        if (cell != start)
        {
            screen.Selection.SelectBarsByMode(screen.Score, start.Track, cell.Track, start.Bar, cell.Bar);
        }

        RefreshSelection();
    }

    public void Release() => anchor = null;

    /// <summary>Esc while the button is down: the choice and the anchor from before the press come back and the press is over; the cursor stays. False when no press is under way.</summary>
    public bool Cancel()
    {
        if (anchor is null)
        {
            return false;
        }

        screen.Selection.Restore(selectedBefore, anchorBefore);
        Release();
        RefreshSelection();
        return true;
    }

    private static bool HasNotes(Track track, int bar) => track.Staves.Any(staff => PlaysNotes(staff.Bars.ElementAtOrDefault(bar)));

    // The played bar, not the written one: a bar with the percent sign has no notes of its own, yet it sounds.
    private static bool PlaysNotes(Bar? bar) =>
        bar is not null && SimileWriter.PlayedBar(bar).Voices.Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0));

    private static OverviewMarks[] MarksOf(Score score)
    {
        var result = new OverviewMarks[score.MasterBars.Count];
        double tempo = score.Tempo;
        for (int index = 0; index < result.Length; index++)
        {
            var masterBar = score.MasterBars[index];
            var previous = index == 0 ? null : score.MasterBars[index - 1];
            var found = OverviewMarks.None;
            if (previous is not null && (masterBar.KeySignature != previous.KeySignature || masterBar.KeySignatureType != previous.KeySignatureType))
            {
                found |= OverviewMarks.Key;
            }

            if (previous is not null && (masterBar.TimeSignatureNumerator != previous.TimeSignatureNumerator || masterBar.TimeSignatureDenominator != previous.TimeSignatureDenominator))
            {
                found |= OverviewMarks.Time;
            }

            // Each place of the bar counts, so a bar that slows down and comes back before its end is marked too.
            foreach (double value in TemposInOrder(masterBar))
            {
                if (value != tempo)
                {
                    found |= OverviewMarks.Tempo;
                    tempo = value;
                }
            }

            if (!SectionMarker.Of(masterBar).IsEmpty)
            {
                found |= OverviewMarks.Section;
            }

            if (JumpCheck.HasJump(masterBar))
            {
                found |= OverviewMarks.Jump;
            }

            result[index] = found;
        }

        return result;
    }

    /// <summary>The tempos of the bar's marks in order of place; of several marks at one place only the last one counts.</summary>
    private static IEnumerable<double> TemposInOrder(MasterBar masterBar) =>
        masterBar.TempoAutomations.GroupBy(mark => mark.RatioPosition).OrderBy(place => place.Key).Select(place => place.Last().Value);

    private static List<BarRun> RunsOf(bool[] flags)
    {
        var runs = new List<BarRun>();
        int start = -1;
        for (int bar = 0; bar <= flags.Length; bar++)
        {
            bool isOn = bar < flags.Length && flags[bar];
            if (isOn && start < 0)
            {
                start = bar;
            }
            else if (!isOn && start >= 0)
            {
                runs.Add(new BarRun(start, bar - 1));
                start = -1;
            }
        }

        return runs;
    }
}
