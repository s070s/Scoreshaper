using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the bars are laid out: lines wrapped at the page width, or one long line to scroll sideways.</summary>
public enum EditorLayout
{
    Page,
    HorizontalLine,
}

/// <summary>A box in the line's own drawing units, measured from the line's top left corner.</summary>
public readonly record struct SpotBox(double X, double Y, double Width, double Height)
{
    public bool Contains(double x, double y) => x >= X && x <= X + Width && y >= Y && y <= Y + Height;
}

/// <summary>Where a bar (a master bar, all shown tracks) is drawn.</summary>
public sealed record BarSpot(int Bar, SpotBox Box);

/// <summary>Where one track's bar is drawn on one staff (standard staff or tab): its box covers the staff lines.</summary>
public sealed record StaffSpot(Bar Bar, StaffKind Kind, SpotBox Box);

/// <summary>Where a beat is drawn, once per staff shown (standard staff and tab).</summary>
public sealed record BeatSpot(Beat Beat, StaffKind Kind, SpotBox Box);

/// <summary>Where a note head (or tab number) is drawn, once per staff shown.</summary>
public sealed record NoteSpot(Note Note, StaffKind Kind, SpotBox Box);

/// <summary>One drawn line of music: its picture, where it sits in the drawing, and where everything on it is.</summary>
public sealed record EditorLine(int FirstBar, int LastBar, SKPicture Picture, double Left, double Top,
    IReadOnlyList<BarSpot> Bars, IReadOnlyList<StaffSpot> Staves, IReadOnlyList<BeatSpot> Beats, IReadOnlyList<NoteSpot> Notes)
{
    public double Width => Picture.CullRect.Width;

    public double Height => Picture.CullRect.Height;
}

/// <summary>
/// Draws only the bars in view for the editor (alphaTab on the sheet surface, no window) and records where every bar,
/// beat and note head is, from alphaTab's layout data. Pictures of unchanged lines are kept; after an edit
/// <see cref="RedrawChangedLine"/> draws the changed line alone, then <see cref="DrawWindow"/> the rest. The song is
/// never drawn whole: that took 170-360 ms per edit, a window of bars 25-55 ms.
/// </summary>
public sealed class EditorPage : IDisposable
{
    public const int MostBarsPerStep = 40;
    public const int FewestBarsPerStep = 12;
    private const int BarsLostPerExtraTrack = 5;
    private const int AutomaticBarsPerRow = -1;

    private readonly Score score;
    private readonly List<double> trackIndexes;
    private readonly EditorLayout layout;
    private readonly double width;
    private readonly bool hideEmptyStaves;
    private readonly Dictionary<(int First, int Last), EditorLine> cache = [];
    private readonly HashSet<int> changedBars = [];
    private List<EditorLine> lines = [];

    /// <param name="tracks">Indexes of the tracks shown.</param>
    /// <param name="width">Page width in drawing units (the line's width for the one-line layout is as long as the bars need).</param>
    /// <param name="hideEmptyStaves">alphaTab's own setting: a track whose bars in a line are all empty is left out of that line (TRK-015).</param>
    public EditorPage(Score score, IEnumerable<int> tracks, EditorLayout layout, double width, bool hideEmptyStaves = false)
    {
        this.score = score;
        trackIndexes = tracks.Select(track => (double)track).ToList();
        this.layout = layout;
        this.width = width;
        this.hideEmptyStaves = hideEmptyStaves;
    }

    /// <summary>The lines of the last drawn window, top to bottom.</summary>
    public IReadOnlyList<EditorLine> Lines => lines;

    /// <summary>How many bars one step draws: fewer the more tracks are shown, so a change still shows in time.</summary>
    public int BarsPerStep => Math.Max(FewestBarsPerStep, MostBarsPerStep - ((trackIndexes.Count - 1) * BarsLostPerExtraTrack));

    /// <summary>Tells the page that a bar changed, so the line holding it is drawn again.</summary>
    public void MarkChanged(int bar) => changedBars.Add(bar);

    /// <summary>Draws the window of bars; lines that are unchanged and break the same way keep their cached picture.</summary>
    public IReadOnlyList<EditorLine> DrawWindow(int firstBar, int barCount = 0)
    {
        int start = Math.Clamp(firstBar, 0, score.MasterBars.Count - 1);
        int count = Math.Min(barCount > 0 ? barCount : BarsPerStep, score.MasterBars.Count - start);
        var drawn = Render(start, count, AutomaticBarsPerRow);
        lines = drawn.Select(UseCachedPicture).ToList();
        cache.Clear();
        lines.ForEach(line => cache[(line.FirstBar, line.LastBar)] = line);
        changedBars.Clear();
        return lines;
    }

    /// <summary>Draws just the line that holds the changed bar, with the bars it had, and puts it in place of the old one.</summary>
    public EditorLine RedrawChangedLine(int bar)
    {
        int index = lines.FindIndex(line => bar >= line.FirstBar && bar <= line.LastBar);
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bar), "The bar is not in the drawn window.");
        }

        var old = lines[index];
        int barCount = old.LastBar - old.FirstBar + 1;
        var redrawn = Render(old.FirstBar, barCount, barCount)[0] with { Top = old.Top };
        lines[index] = redrawn;
        cache.Remove((old.FirstBar, old.LastBar));
        cache[(redrawn.FirstBar, redrawn.LastBar)] = redrawn;
        changedBars.RemoveWhere(changed => changed >= old.FirstBar && changed <= old.LastBar);
        return redrawn;
    }

    /// <summary>The line as pixels at the scale (1 = drawing units), on white.</summary>
    public static SKBitmap ToBitmap(EditorLine line, double scale)
    {
        var bitmap = new SKBitmap((int)Math.Ceiling(line.Width * scale), (int)Math.Ceiling(line.Height * scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.Scale((float)scale);
        canvas.DrawPicture(line.Picture);
        return bitmap;
    }

    public void Dispose()
    {
        foreach (var line in lines.Concat(cache.Values).Distinct())
        {
            line.Picture.Dispose();
        }

        lines.Clear();
        cache.Clear();
    }

    private EditorLine UseCachedPicture(EditorLine fresh)
    {
        bool changed = changedBars.Any(bar => bar >= fresh.FirstBar && bar <= fresh.LastBar);
        if (changed || !cache.TryGetValue((fresh.FirstBar, fresh.LastBar), out var kept))
        {
            return fresh;
        }

        fresh.Picture.Dispose();
        return kept with { Top = fresh.Top, Left = fresh.Left };
    }

    private List<EditorLine> Render(int firstBar, int barCount, int barsPerRow)
    {
        var settings = SheetRenderer.PrintSettings(new SheetSettings());
        settings.Core.IncludeNoteBounds = true;
        settings.Display.LayoutMode = layout == EditorLayout.Page ? LayoutMode.Page : LayoutMode.Horizontal;
        // alphaTab counts the start bar from 1.
        settings.Display.StartBar = firstBar + 1;
        settings.Display.BarCount = barCount;
        settings.Display.BarsPerRow = barsPerRow;
        settings.Display.JustifyLastSystem = true;

        var pieces = new List<Piece>();
        Exception? failure = null;
        var renderer = new ScoreRenderer(settings) { Width = width };
        renderer.PartialRenderFinished.On(piece =>
        {
            if (piece.RenderResult is SKPicture picture)
            {
                pieces.Add(new Piece(piece.X, piece.Y, picture, (int)piece.FirstMasterBarIndex));
            }
        });
        renderer.Error.On(error => failure = error);

        // Drawing reads the song's display rules, so they are set for the drawing only and put back (they are saved in the file).
        var style = score.Stylesheet;
        bool hadHidingOn = style.HideEmptyStaves;
        bool hadFirstSystemHidingOn = style.HideEmptyStavesInFirstSystem;
        try
        {
            style.HideEmptyStaves = hideEmptyStaves;
            style.HideEmptyStavesInFirstSystem = hideEmptyStaves;
            renderer.RenderScore(score, trackIndexes, null!);
            if (failure != null)
            {
                throw new InvalidDataException($"alphaTab could not draw these bars: {failure.Message}", failure);
            }

            return LinesOf(pieces, renderer.BoundsLookup!);
        }
        finally
        {
            style.HideEmptyStaves = hadHidingOn;
            style.HideEmptyStavesInFirstSystem = hadFirstSystemHidingOn;
            renderer.Destroy();
        }
    }

    /// <summary>
    /// One line per row of staff systems (alphaTab's one-line layout cuts a long line into several systems at the same
    /// height): its pieces joined into one picture.
    /// </summary>
    private static List<EditorLine> LinesOf(List<Piece> pieces, BoundsLookup lookup)
    {
        var lines = new List<EditorLine>();
        foreach (var row in lookup.StaffSystems.GroupBy(system => Math.Round(system.RealBounds.Y)))
        {
            var masterBars = row.SelectMany(system => system.Bars).ToList();
            var own = pieces.Where(piece => masterBars.Any(bar => (int)bar.Index == piece.FirstBar)).ToList();
            if (own.Count == 0)
            {
                continue;
            }

            double left = own.Min(piece => piece.X);
            double top = own.Min(piece => piece.Y);
            var staffBars = masterBars.SelectMany(masterBar => masterBar.Bars).ToList();
            var kinds = StaffKinds(staffBars);
            lines.Add(new EditorLine(
                (int)masterBars.Min(bar => bar.Index), (int)masterBars.Max(bar => bar.Index), Combine(own, left, top), left, top,
                masterBars.Select(bar => new BarSpot((int)bar.Index, Box(bar.RealBounds, left, top))).ToList(),
                staffBars.Select(bar => new StaffSpot(bar.Bar, kinds[bar], Box(bar.RealBounds, left, top))).ToList(),
                staffBars.SelectMany(bar => bar.Beats.Select(beat => new BeatSpot(beat.Beat, kinds[bar], Box(beat.RealBounds, left, top)))).ToList(),
                staffBars.SelectMany(bar => bar.Beats.SelectMany(beat => beat.Notes ?? []).Select(note => new NoteSpot(note.Note, kinds[bar], Box(note.NoteHeadBounds, left, top)))).ToList()));
        }

        // Pieces that belong to no line (alphaTab's credit line after the music) are not kept.
        pieces.Where(piece => !lines.Any(line => line.Picture == piece.Picture)).ToList().ForEach(piece => piece.Picture.Dispose());
        return lines.OrderBy(line => line.Top).ToList();
    }

    /// <summary>
    /// alphaTab gives a staff that shows both its standard notation and its tab two bounds for the same bar and does not
    /// say which is which; the standard staff is drawn above the tab.
    /// </summary>
    private static Dictionary<BarBounds, StaffKind> StaffKinds(List<BarBounds> staffBars)
    {
        var kinds = new Dictionary<BarBounds, StaffKind>();
        foreach (var sameBar in staffBars.GroupBy(bounds => bounds.Bar))
        {
            var staff = sameBar.Key.Staff;
            var fromTop = sameBar.OrderBy(bounds => bounds.RealBounds.Y).ToList();
            for (int index = 0; index < fromTop.Count; index++)
            {
                bool isTab = staff.ShowTablature && (!staff.ShowStandardNotation || index == fromTop.Count - 1);
                kinds[fromTop[index]] = isTab ? StaffKind.Tab : StaffKind.Standard;
            }
        }

        return kinds;
    }

    private static SpotBox Box(Bounds bounds, double left, double top) => new(bounds.X - left, bounds.Y - top, bounds.W, bounds.H);

    private static SKPicture Combine(List<Piece> own, double left, double top)
    {
        if (own.Count == 1)
        {
            return own[0].Picture;
        }

        double right = own.Max(piece => piece.X + piece.Picture.CullRect.Width);
        double bottom = own.Max(piece => piece.Y + piece.Picture.CullRect.Height);
        using var recorder = new SKPictureRecorder();
        var canvas = recorder.BeginRecording(SKRect.Create((float)(right - left), (float)(bottom - top)));
        foreach (var piece in own)
        {
            canvas.DrawPicture(piece.Picture, (float)(piece.X - left), (float)(piece.Y - top));
            piece.Picture.Dispose();
        }

        return recorder.EndRecording();
    }

    private sealed record Piece(double X, double Y, SKPicture Picture, int FirstBar);
}
