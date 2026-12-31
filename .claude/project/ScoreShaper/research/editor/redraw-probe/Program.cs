// SS-EDITOR-RESEARCH probe (FR-005): redraw time after one changed note and click-to-note mapping with alphaTab 1.8.4,
// drawn on ScoreShaper's own sheet surface (vector pictures, no window). Prints one JSON object per song.
// Usage: dotnet run -c Release -- [runs]   (default 20 edits per song)
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AlphaTab;
using AlphaTab.Model;
using AlphaTab.Rendering;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Sheets;
using SkiaSharp;

const int PageWidth = 1200;
const int FullRenderRuns = 5;
const int WindowBars = 40;
// How far (drawing units, about one staff space) a click may miss a note head and still pick it.
const double ClickTolerance = 8;
// The drawing surface SheetRenderer registers in its static constructor (Core/Sheets/SheetRenderer.cs, EngineName).
const string SheetEngine = "scoreshaper-sheet";

int editRuns = args.Length > 0 ? int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 20;
_ = SheetRenderer.StaffHeight; // registers the sheet surface and warms alphaTab up

var songs = new (string Name, string AlphaTex)[]
{
    ("guitar-400-bars", SongMaker.Guitar(400)),
    ("band-150-bars-3-tracks", SongMaker.Band(150)),
};

foreach (var (name, alphaTex) in songs)
{
    var result = Measure(name, alphaTex, editRuns);
    Console.WriteLine(JsonSerializer.Serialize(result));
}

static Dictionary<string, object> Measure(string name, string alphaTex, int editRuns)
{
    var score = ScoreReader.ImportAlphaTex(alphaTex);
    var settings = EditorSettings();
    var renderer = new ScoreRenderer(settings) { Width = PageWidth };
    Exception? failure = null;
    renderer.Error.On(error => failure = error);
    var trackIndexes = score.Tracks.Select(track => track.Index).ToList();

    // Full layout and drawing of the whole song, as when a song is opened.
    var fullTimes = new List<double>();
    for (int run = 0; run <= FullRenderRuns; run++)
    {
        var watch = Stopwatch.StartNew();
        renderer.RenderScore(score, trackIndexes, null!);
        watch.Stop();
        if (run > 0)
        {
            fullTimes.Add(watch.Elapsed.TotalMilliseconds);
        }
    }

    ThrowIfFailed(failure);
    int systemsAfterOpen = renderer.BoundsLookup!.StaffSystems.Count;

    // One changed note, then: finish the changed bar's voice, finish the whole song, redraw from the changed bar, redraw all.
    var random = new Random(1);
    var voiceFinishTimes = new List<double>();
    var scoreFinishTimes = new List<double>();
    var partialTimes = new List<double>();
    var fullAfterEditTimes = new List<double>();
    int sameSystems = 0;
    int changedNoteFound = 0;
    var guitarBars = score.Tracks[0].Staves[0].Bars;
    for (int run = 0; run < editRuns; run++)
    {
        var bar = guitarBars[random.Next(guitarBars.Count)];
        var note = bar.Voices[0].Beats.SelectMany(beat => beat.Notes).ElementAt(0);
        note.Fret = (note.Fret + 1) % 13;

        var watch = Stopwatch.StartNew();
        bar.Voices[0].Finish(settings);
        voiceFinishTimes.Add(watch.Elapsed.TotalMilliseconds);

        watch.Restart();
        score.Finish(settings);
        scoreFinishTimes.Add(watch.Elapsed.TotalMilliseconds);

        watch.Restart();
        renderer.Render(new EditHints { FirstChangedMasterBar = bar.Index });
        partialTimes.Add(watch.Elapsed.TotalMilliseconds);
        ThrowIfFailed(failure);
        int linesAfterPartial = renderer.BoundsLookup!.StaffSystems.Count;
        if (renderer.BoundsLookup.FindBeat(note.Beat) != null)
        {
            changedNoteFound++;
        }

        watch.Restart();
        renderer.Render(null);
        fullAfterEditTimes.Add(watch.Elapsed.TotalMilliseconds);
        ThrowIfFailed(failure);
        if (renderer.BoundsLookup!.StaffSystems.Count == linesAfterPartial)
        {
            sameSystems++;
        }
        else if (run == 0)
        {
            Console.Error.WriteLine($"{name}: lines after redraw from bar {bar.Index}: {linesAfterPartial}; after full redraw: {renderer.BoundsLookup.StaffSystems.Count}");
        }
    }

    var clicks = MeasureClicks(renderer.BoundsLookup!);
    renderer.Destroy();
    var windowTimes = MeasureWindowRedraw(score, trackIndexes, editRuns);

    return new Dictionary<string, object>
    {
        ["song"] = name,
        ["bars"] = score.MasterBars.Count,
        ["tracks"] = score.Tracks.Count,
        ["notes"] = score.Tracks.Sum(track => track.Staves[0].Bars.Sum(bar => bar.Voices[0].Beats.Sum(beat => beat.Notes.Count))),
        ["lines"] = systemsAfterOpen,
        ["openFullRenderMs"] = Summary(fullTimes),
        ["editVoiceFinishMs"] = Summary(voiceFinishTimes),
        ["editScoreFinishMs"] = Summary(scoreFinishTimes),
        ["editRedrawFromChangedBarMs"] = Summary(partialTimes),
        ["editRedrawAllMs"] = Summary(fullAfterEditTimes),
        ["editRedrawWindowOf40BarsMs"] = Summary(windowTimes.Layout),
        ["windowToPixelsMs"] = Summary(windowTimes.Pixels),
        ["edits"] = editRuns,
        ["editsSameLinesPartialAndFull"] = sameSystems,
        ["editsChangedBeatFound"] = changedNoteFound,
        ["click"] = clicks,
    };
}

// Clicks on the centre of every drawn note head: is the same note found, and how long does one lookup take?
static Dictionary<string, object> MeasureClicks(BoundsLookup lookup)
{
    var noteBounds = lookup.StaffSystems
        .SelectMany(system => system.Bars)
        .SelectMany(masterBar => masterBar.Bars)
        .SelectMany(bar => bar.Beats)
        .SelectMany(beat => beat.Notes ?? [])
        .ToList();
    foreach (var step in new[] { "line", "bar", "beat", "note" })
    {
        Counters.LookupMisses[step] = 0;
    }

    // alphaTab's own lookup (GetBeatAtPos) picks the beat by x only, across all tracks (made for the play cursor).
    int rightWithAlphaTab = 0;
    var watch = Stopwatch.StartNew();
    foreach (var bounds in noteBounds)
    {
        var (x, y) = Centre(bounds.NoteHeadBounds);
        var beat = lookup.GetBeatAtPos(x, y);
        var note = beat == null ? null : lookup.GetNoteAtPos(beat, x, y);
        if (note == bounds.Note)
        {
            rightWithAlphaTab++;
        }
    }

    double alphaTabMicroseconds = watch.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, noteBounds.Count);

    // ScoreShaper's own lookup: line by y, bar by x, staff by y, then the beat and note alphaTab finds in that staff.
    int rightWithOwnLookup = 0;
    watch.Restart();
    foreach (var bounds in noteBounds)
    {
        var (x, y) = Centre(bounds.NoteHeadBounds);
        if (FindNoteAt(lookup, x, y) == bounds.Note)
        {
            rightWithOwnLookup++;
        }
    }

    double ownMicroseconds = watch.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, noteBounds.Count);
    return new Dictionary<string, object>
    {
        ["noteHeads"] = noteBounds.Count,
        ["rightNoteAlphaTabLookup"] = rightWithAlphaTab,
        ["microsecondsPerClickAlphaTab"] = Math.Round(alphaTabMicroseconds, 1),
        ["rightNoteOwnLookup"] = rightWithOwnLookup,
        ["ownLookupMisses"] = new Dictionary<string, int>(Counters.LookupMisses),
        ["microsecondsPerClickOwn"] = Math.Round(ownMicroseconds, 1),
    };
}

static (double X, double Y) Centre(Bounds bounds) => (bounds.X + (bounds.W / 2), bounds.Y + (bounds.H / 2));

static bool Contains(double start, double size, double value) => value >= start && value <= start + size;

static Note? FindNoteAt(BoundsLookup lookup, double x, double y)
{
    var system = lookup.StaffSystems.FirstOrDefault(line => Contains(line.RealBounds.Y, line.RealBounds.H, y));
    var masterBar = system?.Bars.FirstOrDefault(bar => Contains(bar.RealBounds.X, bar.RealBounds.W, x));
    if (masterBar == null)
    {
        Counters.LookupMisses[masterBar == null && system == null ? "line" : "bar"]++;
        return null;
    }

    // Every staff of every track in this bar (standard and tab are separate staves); the note head closest to the
    // click wins, a head under the pointer has distance 0. A bar holds few notes, so checking them all is cheap.
    var closest = masterBar.Bars
        .SelectMany(bar => bar.Beats)
        .SelectMany(beat => beat.Notes ?? [])
        .MinBy(note => Distance(note.NoteHeadBounds, x, y));
    if (closest == null || Distance(closest.NoteHeadBounds, x, y) > ClickTolerance)
    {
        Counters.LookupMisses["note"]++;
        return null;
    }

    return closest.Note;
}

// Distance from a point to a box; 0 inside the box.
static double Distance(Bounds box, double x, double y)
{
    double outsideX = Math.Max(0, Math.Max(box.X - x, x - (box.X + box.W)));
    double outsideY = Math.Max(0, Math.Max(box.Y - y, y - (box.Y + box.H)));
    return Math.Sqrt((outsideX * outsideX) + (outsideY * outsideY));
}

// Draws only the bars around the change (what a window shows), as an alternative when redrawing the whole song is slow.
// Also turns the drawn lines into screen pixels (what a WPF window would show), so the time covers edit to picture.
static (List<double> Layout, List<double> Pixels) MeasureWindowRedraw(Score score, IList<double> trackIndexes, int editRuns)
{
    var layoutTimes = new List<double>();
    var pixelTimes = new List<double>();
    var random = new Random(2);
    for (int run = 0; run <= editRuns; run++)
    {
        var settings = EditorSettings();
        int firstBar = Math.Max(1, random.Next(score.MasterBars.Count) - (WindowBars / 2));
        settings.Display.StartBar = firstBar;
        settings.Display.BarCount = WindowBars;
        var renderer = new ScoreRenderer(settings) { Width = PageWidth };
        var pieces = new List<(double X, double Y, SKPicture Picture)>();
        renderer.PartialRenderFinished.On(piece =>
        {
            if (piece.RenderResult is SKPicture picture)
            {
                pieces.Add((piece.X, piece.Y, picture));
            }
        });
        var watch = Stopwatch.StartNew();
        renderer.RenderScore(score, trackIndexes, null!);
        watch.Stop();
        double layoutMilliseconds = watch.Elapsed.TotalMilliseconds;

        watch.Restart();
        int height = (int)Math.Ceiling(pieces.Max(piece => piece.Y + piece.Picture.CullRect.Height));
        using (var surface = SKSurface.Create(new SKImageInfo(PageWidth, height)))
        {
            surface.Canvas.Clear(SKColors.White);
            foreach (var (x, y, picture) in pieces)
            {
                surface.Canvas.DrawPicture(picture, (float)x, (float)y);
            }

            surface.Canvas.Flush();
        }

        watch.Stop();
        renderer.Destroy();
        pieces.ForEach(piece => piece.Picture.Dispose());
        if (run > 0)
        {
            layoutTimes.Add(layoutMilliseconds);
            pixelTimes.Add(watch.Elapsed.TotalMilliseconds);
        }
    }

    return (layoutTimes, pixelTimes);
}

static Settings EditorSettings()
{
    var settings = ScoreReader.CreateAlphaTabSettings();
    settings.Core.Engine = SheetEngine;
    settings.Core.EnableLazyLoading = false;
    settings.Core.IncludeNoteBounds = true;
    settings.Display.LayoutMode = LayoutMode.Page;
    return settings;
}

static Dictionary<string, double> Summary(List<double> times)
{
    var sorted = times.Order().ToList();
    return new Dictionary<string, double>
    {
        ["median"] = Math.Round(sorted[sorted.Count / 2], 1),
        ["worst"] = Math.Round(sorted[^1], 1),
    };
}

static void ThrowIfFailed(Exception? failure)
{
    if (failure != null)
    {
        throw new InvalidOperationException("alphaTab could not draw the song: " + failure.Message, failure);
    }
}

/// <summary>Where the own click lookup stopped, per step, for the last song measured.</summary>
internal static class Counters
{
    public static readonly Dictionary<string, int> LookupMisses = [];
}

/// <summary>Tells alphaTab which bar changed, so it lays out and draws again from that bar on.</summary>
internal sealed class EditHints : RenderHints
{
    public bool? ReuseViewport { get; set; }

    public double? FirstChangedMasterBar { get; set; }
}

/// <summary>Generated test songs in alphaTex (the same text format the app's tests use).</summary>
internal static class SongMaker
{
    private static readonly string[] GuitarFrets = ["0.6", "3.6", "2.5", "0.4", "2.4", "3.5", "5.3", "7.2"];

    public static string Guitar(int barCount) => "\\title \"Probe\" . " + GuitarTrack(barCount);

    public static string Band(int barCount)
    {
        var text = new StringBuilder("\\title \"Probe band\" . ");
        text.Append(GuitarTrack(barCount));
        text.Append(" \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":4 0.4 3.4 2.3 0.3 | ");
        }

        text.Append(" \\track \"Drums\" \\instrument percussion ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":8 36 42 38 42 36 42 38 42 | ");
        }

        return text.ToString();
    }

    // Eight eighth notes per bar, a three-note chord on the first beat of every second bar.
    private static string GuitarTrack(int barCount)
    {
        var text = new StringBuilder("\\track \"Guitar\" ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":8 ");
            text.Append(bar % 2 == 0 ? "(0.6 2.5 2.4) " : GuitarFrets[bar % GuitarFrets.Length] + " ");
            for (int beat = 1; beat < 8; beat++)
            {
                text.Append(GuitarFrets[(bar + beat) % GuitarFrets.Length]).Append(' ');
            }

            text.Append("| ");
        }

        return text.ToString();
    }
}
