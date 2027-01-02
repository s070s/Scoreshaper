using System.Diagnostics;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Budgets;
using SkiaSharp;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class EditorPageTests(ITestOutputHelper output)
{
    private const double PageWidth = 1200;
    private const int ProbeEdits = 20;
    private const int ProbeBars = 150;

    // Guitar (chords and single notes), bass and drums, like a small band; barCount bars each.
    private static string Band(int barCount, bool emptyBass = false)
    {
        var text = new StringBuilder("\\title \"Page\" . \\track \"Guitar\" ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(bar % 2 == 0 ? ":8 (0.6 2.5 2.4) 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | " : ":8 3.6 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | ");
        }

        text.Append("\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(emptyBass ? ":4 r r r r | " : ":4 0.4 3.4 2.3 0.3 | ");
        }

        text.Append("\\track \"Drums\" \\instrument percussion ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":8 36 42 38 42 36 42 38 42 | ");
        }

        return text.ToString();
    }

    private static int ShownTracks(Score score) => score.Tracks.Count;

    [Fact]
    public void Window_RecordsEveryNoteHeadOnceForEachStaffShown()
    {
        var score = TestSongs.FromAlphaTex(Band(30));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);

        var lines = page.DrawWindow(0, 30);

        int expected = score.Tracks.SelectMany(track => track.Staves).Sum(staff =>
            staff.Bars.Sum(bar => bar.Voices[0].Beats.Sum(beat => beat.Notes.Count)) * ((staff.ShowStandardNotation ? 1 : 0) + (staff.ShowTablature ? 1 : 0)));
        Assert.Equal(expected, lines.Sum(line => line.Notes.Count));
        Assert.All(lines.SelectMany(line => line.Notes), spot => Assert.True(spot.Box.Width > 0 && spot.Box.Height > 0));
        Assert.Equal(30, lines.Sum(line => line.Bars.Count));
        Assert.True(lines.Sum(line => line.Beats.Count) >= lines.Sum(line => line.Bars.Count));
    }

    [Fact]
    public void PageLayout_CoversTheRequestedBarsInLinesInOrder()
    {
        var score = TestSongs.FromAlphaTex(Band(40));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);

        var lines = page.DrawWindow(10, 20);

        Assert.True(lines.Count > 1);
        Assert.Equal(10, lines[0].FirstBar);
        Assert.Equal(29, lines[^1].LastBar);
        for (int index = 1; index < lines.Count; index++)
        {
            Assert.Equal(lines[index - 1].LastBar + 1, lines[index].FirstBar);
            Assert.True(lines[index].Top > lines[index - 1].Top);
        }
    }

    [Fact]
    public void HorizontalLayout_DrawsTheRequestedBarsAsOneLine()
    {
        var score = TestSongs.FromAlphaTex(Band(40));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.HorizontalLine, PageWidth);

        var lines = page.DrawWindow(5, 25);

        var line = Assert.Single(lines);
        Assert.Equal((5, 29), (line.FirstBar, line.LastBar));
        Assert.True(line.Width > PageWidth);
        Assert.True(line.Notes.Count > 0);
    }

    [Fact]
    public void Redraw_KeepsPicturesOfUnchangedLinesAndDrawsTheChangedOneAlone()
    {
        var score = TestSongs.FromAlphaTex(Band(40));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        var before = page.DrawWindow(0, 24).ToList();
        var changedLine = before[1];
        var note = score.Tracks[0].Staves[0].Bars[changedLine.FirstBar].Voices[0].Beats[1].Notes[0];

        note.Fret = 9;
        var redrawn = page.RedrawChangedLine(changedLine.FirstBar);
        var after = page.DrawWindow(0, 24);

        Assert.NotSame(changedLine.Picture, redrawn.Picture);
        Assert.Equal((changedLine.FirstBar, changedLine.LastBar), (redrawn.FirstBar, redrawn.LastBar));
        Assert.NotSame(redrawn.Picture, after[1].Picture);
        Assert.Same(before[0].Picture, after[0].Picture);
        // The lines below the first are drawn anew every time, with the same bars at the same size.
        Assert.NotSame(before[2].Picture, after[2].Picture);
        Assert.Equal((before[2].FirstBar, before[2].LastBar, before[2].Width, before[2].Height), (after[2].FirstBar, after[2].LastBar, after[2].Width, after[2].Height));
    }

    [Fact]
    public void MarkChanged_DrawsThatLineAgainInTheNextWindow()
    {
        var score = TestSongs.FromAlphaTex(Band(40));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        var before = page.DrawWindow(0, 24).ToList();

        page.MarkChanged(before[1].FirstBar);
        var after = page.DrawWindow(0, 24);

        Assert.NotSame(before[1].Picture, after[1].Picture);
        Assert.Same(before[0].Picture, after[0].Picture);
    }

    [Fact]
    public void AChangeInTheBarBeforeTheWindow_DrawsItsFirstLineAgain()
    {
        var score = TestSongs.FromAlphaTex(Band(40));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        var before = page.DrawWindow(8, 16).ToList();
        var kept = page.DrawWindow(8, 16);
        Assert.Same(before[0].Picture, kept[0].Picture);

        page.MarkChanged(7);
        var after = page.DrawWindow(8, 16);

        Assert.NotSame(before[0].Picture, after[0].Picture);
    }

    [Fact]
    public void BarsPerStep_ShrinksWithTheTracksShown()
    {
        var score = TestSongs.FromAlphaTex(Band(4));
        using var one = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        using var six = new EditorPage(score, [0, 1, 2, 3, 4, 5], EditorLayout.Page, PageWidth);

        Assert.Equal(40, one.BarsPerStep);
        Assert.InRange(six.BarsPerStep, 12, 20);
    }

    [Fact]
    public void HideEmptyStaves_LeavesOutATrackThatIsEmptyInTheLineAndKeepsTheSongsOwnSetting()
    {
        var score = TestSongs.FromAlphaTex(Band(8, emptyBass: true));
        using var shown = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        using var hidden = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth, hideEmptyStaves: true);

        double shownHeight = shown.DrawWindow(0, 8).Sum(line => line.Height);
        double hiddenHeight = hidden.DrawWindow(0, 8).Sum(line => line.Height);

        Assert.True(hiddenHeight < shownHeight, $"{hiddenHeight} vs {shownHeight}");
        Assert.False(score.Stylesheet.HideEmptyStaves);
    }

    [Fact]
    public void ToBitmap_DrawsTheLineAtTheScale()
    {
        var score = TestSongs.FromAlphaTex(Band(8));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        var line = page.DrawWindow(0, 8)[0];

        using var bitmap = EditorTestParts.Bitmap(line, 2);

        Assert.Equal((int)Math.Ceiling(line.Width * 2), bitmap.Width);
        Assert.Contains(Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, bitmap.Height / 2)), pixel => pixel != SKColors.White);
    }

    /// <summary>The probe for the speed target: after one edit, redraw the changed line and turn it into pixels. Reported in the test output.</summary>
    [BudgetFact]
    [Trait("Category", "Budget")]
    public void Probe_ChangedLineRedrawAndPixelTimes()
    {
        var score = TestSongs.FromAlphaTex(Band(ProbeBars));
        using var page = new EditorPage(score, [0, 1, 2], EditorLayout.Page, PageWidth);
        page.DrawWindow(0, page.BarsPerStep);
        var random = new Random(1);
        var redrawTimes = new List<double>();
        var pixelTimes = new List<double>();

        for (int edit = 0; edit <= ProbeEdits; edit++)
        {
            var line = page.Lines[random.Next(page.Lines.Count)];
            var note = score.Tracks[0].Staves[0].Bars[line.FirstBar].Voices[0].Beats[1].Notes[0];
            note.Fret = (note.Fret + 1) % 13;
            var watch = Stopwatch.StartNew();
            var redrawn = page.RedrawChangedLine(line.FirstBar);
            double redrawMilliseconds = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            using var bitmap = EditorTestParts.Bitmap(redrawn, 1);
            if (edit > 0)
            {
                redrawTimes.Add(redrawMilliseconds);
                pixelTimes.Add(watch.Elapsed.TotalMilliseconds);
            }
        }

        output.WriteLine($"{ShownTracks(score)} tracks, {page.BarsPerStep} bars per step, {page.Lines.Count} lines, {ProbeEdits} edits");
        output.WriteLine($"changed line redraw ms: median {Median(redrawTimes):F1}, worst {redrawTimes.Max():F1}");
        output.WriteLine($"changed line to pixels ms: median {Median(pixelTimes):F1}, worst {pixelTimes.Max():F1}");
        var window = Stopwatch.StartNew();
        page.MarkChanged(0);
        page.DrawWindow(0);
        output.WriteLine($"whole window redraw ms: {window.Elapsed.TotalMilliseconds:F1}");
    }

    // More than two of alphaTab's pieces of ten bars, each of which lists the whole line again.
    private const int LongLineBars = 25;

    private static EditorLine DrawLongLine(Score score, EditorPage page)
    {
        var line = Assert.Single(page.DrawWindow(0, LongLineBars));
        var staff = score.Tracks[0].Staves[0];
        Assert.True(staff.ShowStandardNotation && staff.ShowTablature);
        return line;
    }

    [Fact]
    public void LineView_ListsEveryBarAndNoteOnce_WithOneNotesStaffAndOneTabStaffForEachBar()
    {
        var score = TestSongs.FromAlphaTex(Band(LongLineBars));
        using var page = new EditorPage(score, [0], EditorLayout.HorizontalLine, PageWidth);

        var line = DrawLongLine(score, page);

        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.Equal(Enumerable.Range(0, LongLineBars), line.Bars.Select(spot => spot.Bar));
        Assert.Equal(2 * bars.Sum(bar => bar.Voices[0].Beats.Sum(beat => beat.Notes.Count)), line.Notes.Count);
        Assert.Equal(line.Notes.Count, line.Notes.Select(spot => (spot.Note, spot.Kind)).Distinct().Count());
        Assert.All(bars, bar => Assert.Equal([StaffKind.Standard, StaffKind.Tab], line.Staves.Where(spot => spot.Bar == bar).OrderBy(spot => spot.Box.Y).Select(spot => spot.Kind)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(14)]
    public void LineView_AClickOnEveryStringOfTheTab_FindsThatString(int bar)
    {
        var score = TestSongs.FromAlphaTex(Band(LongLineBars));
        using var page = new EditorPage(score, [0], EditorLayout.HorizontalLine, PageWidth);
        var line = DrawLongLine(score, page);
        var tab = line.Staves.First(spot => spot.Kind == StaffKind.Tab && spot.Bar.Index == bar);
        var beat = line.Beats.First(spot => spot.Kind == StaffKind.Tab && spot.Beat.Voice.Bar == tab.Bar && spot.Beat.Index == 0);
        int strings = tab.Bar.Staff.Tuning.Count;
        double spacing = tab.Box.Height / (strings - 1);

        for (int number = 1; number <= strings; number++)
        {
            var hit = HitTest.Find(line, beat.Box.X + (beat.Box.Width / 2), tab.Box.Y + ((strings - number) * spacing), 1);

            Assert.Equal((StaffKind.Tab, (int?)number), (hit!.Kind, hit.StringNumber));
        }
    }

    [Fact]
    public void LineView_ASelectedNote_IsPaintedOnceOnEachStaff()
    {
        var score = TestSongs.FromAlphaTex(Band(LongLineBars));
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetLayout(EditorLayout.HorizontalLine);
        screen.Selection.SelectNote(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].Notes[0]);

        screen.Draw().Dispose();

        Assert.Equal(2, EditorOverlay.Build(screen).Count(shape => shape.Kind == OverlayKind.SelectedNote));
    }

    private static double Median(List<double> times) => times.Order().ElementAt(times.Count / 2);
}
