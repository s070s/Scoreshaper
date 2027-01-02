using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Budgets;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Music;
using SkiaSharp;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class EditorScreenTests(ITestOutputHelper output)
{
    private const int AreaWidth = 1100;
    private const int AreaHeight = 700;
    private const int ProbeEdits = 20;
    private const int ProbeBars = 300;
    private const int FourCores = 0xF;

    // Guitar, bass and drums like a small band, barCount bars each, and as many extra guitar tracks as asked.
    private static string Band(int barCount, int extraGuitars = 0, string firstBars = "")
    {
        var text = new StringBuilder("\\title \"Screen\" . \\track \"Guitar\" ");
        text.Append(firstBars);
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":8 3.6 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | ");
        }

        for (int guitar = 0; guitar < extraGuitars; guitar++)
        {
            text.Append("\\track \"Guitar ").Append(guitar + 2).Append("\" ");
            for (int bar = 0; bar < barCount; bar++)
            {
                text.Append(":8 0.6 2.5 2.4 3.5 5.3 7.2 5.3 3.5 | ");
            }
        }

        text.Append("\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ");
        for (int bar = 0; bar < barCount; bar++)
        {
            text.Append(":4 0.4 3.4 2.3 0.3 | ");
        }

        return text.ToString();
    }

    private static EditorScreen OpenScreen(string alphaTex, EditorLayout layout = EditorLayout.Page)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.SetLayout(layout);
        return screen;
    }

    private static int InkPixels(SKBitmap bitmap)
    {
        int ink = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                ink += bitmap.GetPixel(x, y).Alpha > 0 ? 1 : 0;
            }
        }

        return ink;
    }

    [Fact]
    public void Draw_MakesABitmapTheSizeOfTheAreaWithMusicOnIt()
    {
        using var screen = OpenScreen(Band(60));

        using var bitmap = screen.Draw();

        Assert.Equal((AreaWidth, AreaHeight), (bitmap.Width, bitmap.Height));
        Assert.True(InkPixels(bitmap) > 1000);
        Assert.NotEmpty(screen.Placed);
    }

    [Fact]
    public void Draw_LeavesOutTheGapOfTheTuningHeader()
    {
        using var screen = OpenScreen(Band(60));
        screen.ScrollToBar(20);

        using var bitmap = screen.Draw();

        Assert.Equal(12, screen.Placed[0].Y);
        Assert.InRange(screen.Placed[0].Line.FirstBar, 10, 20);
    }

    [Fact]
    public void ScrollLines_MovesTheWindowByLinesAndBackWithoutTheCursor()
    {
        using var screen = OpenScreen(Band(80));
        using var first = screen.Draw();
        int secondLineStart = screen.Placed[1].Line.FirstBar;

        screen.ScrollLines(1);
        Assert.Equal(secondLineStart, screen.FirstBar);
        using var scrolled = screen.Draw();
        Assert.Equal(secondLineStart, screen.Placed[0].Line.FirstBar);

        screen.ScrollLines(-1);
        Assert.True(screen.FirstBar < secondLineStart);
        screen.ScrollLines(-50);
        Assert.Equal(0, screen.FirstBar);
        screen.ScrollToBar(1000);
        using var last = screen.Draw();
        Assert.Equal(79, screen.Placed[^1].Line.LastBar);
    }

    [Fact]
    public void PageView_LineBreaksStayFixedWhereverTheCursorMoves()
    {
        using var screen = OpenScreen(Band(80));
        var songLineStarts = new List<int>();
        for (int line = 0; line < 12; line++)
        {
            using var bitmap = screen.Draw();
            songLineStarts.Add(screen.FirstBar);
            screen.ScrollLines(1);
        }

        Assert.Equal(0, songLineStarts[0]);
        for (int bar = 0; bar < songLineStarts[^1]; bar += 3)
        {
            screen.Cursor.GoToBar(bar);
            screen.ShowCursor();
            using var bitmap = screen.Draw();

            Assert.Contains(screen.Placed[0].Line.FirstBar, songLineStarts);
            Assert.InRange(bar, screen.Placed[0].Line.FirstBar, screen.Placed[^1].Line.LastBar);
        }
    }

    [Fact]
    public void PageView_LineStartsStayCorrectAfterAnEditInTheMiddleOfTheSong()
    {
        using var screen = OpenScreen(Band(80));
        for (int line = 0; line < 12; line++)
        {
            using var bitmap = screen.Draw();
            screen.ScrollLines(1);
        }

        // An empty bar in bar 20 changes the lines after it; then the cursor goes far below it.
        Assert.True(screen.Apply(new InsertBarsCommand(20, 1)).Success);
        screen.Cursor.GoToBar(50);
        screen.ShowCursor();
        using var shown = screen.Draw();
        int windowStart = screen.Placed[0].Line.FirstBar;

        // A second screen on the edited song, scrolled line by line from bar 1, has the song's true line starts.
        var trueStarts = new List<int>();
        using var freshScreen = new EditorScreen(new EditorSong(screen.Score, "", SongPlace.New, [], []));
        freshScreen.SetViewport(AreaWidth, AreaHeight, 1);
        for (int line = 0; line < 20; line++)
        {
            using var bitmap = freshScreen.Draw();
            trueStarts.Add(freshScreen.FirstBar);
            freshScreen.ScrollLines(1);
        }

        Assert.Contains(windowStart, trueStarts);
    }

    [Fact]
    public void Zoom_StepsInTensFrom30To200PercentAndStopsThere()
    {
        using var screen = OpenScreen(Band(8));
        Assert.Equal(1, screen.Zoom);

        screen.StepZoom(1);
        Assert.Equal(1.1, screen.Zoom);
        for (int step = 0; step < 20; step++)
        {
            screen.StepZoom(1);
        }

        Assert.Equal(2, screen.Zoom);
        for (int step = 0; step < 30; step++)
        {
            screen.StepZoom(-1);
        }

        Assert.Equal(0.3, screen.Zoom);
        screen.StepZoom(7);
        Assert.Equal(1, screen.Zoom);
        Assert.Equal(18, EditorScreen.ZoomSteps.Count);
    }

    [Fact]
    public void FitWidth_MakesTheSheetFillTheArea_FollowsItsSize_AndAStepEndsIt()
    {
        using var screen = OpenScreen(Band(8));

        screen.SetFitsWidth(true);
        using var first = screen.Draw();
        double sheetPixels = EditorSheet.WidthUnits * screen.DrawScale;
        Assert.InRange(sheetPixels, AreaWidth - 40, AreaWidth);

        screen.SetViewport(1600, AreaHeight, 1);
        Assert.InRange(EditorSheet.WidthUnits * screen.DrawScale, 1560, 1600);

        screen.StepZoom(-1);
        Assert.False(screen.FitsWidth);
        Assert.Equal(1.9, screen.Zoom);
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        Assert.Equal(1.9, screen.Zoom);
    }

    [Fact]
    public void PageLayout_ABarWiderThanTheArea_ScrollsSideways_AndAFittingSheetDoesNot()
    {
        string denseBar = ":32 " + string.Join(' ', Enumerable.Repeat("(3.6 5.5 5.4 4.3)", 32)) + " | ";
        using var screen = OpenScreen("\\title \"Dense\" . \\track \"Guitar\" " + denseBar + denseBar);
        using var fitting = screen.Draw();
        Assert.Equal(0, screen.SideScrollPixels);

        screen.SetViewport(300, AreaHeight, 1);
        screen.SetZoom(2);
        using var narrow = screen.Draw();
        Assert.True(screen.SideScrollPixels > 0);
        double startX = screen.Placed[0].X;

        double offset = screen.SideScrollPixels / 2;
        screen.ScrollSideways(offset);
        using var scrolled = screen.Draw();
        Assert.Equal(startX - offset, screen.Placed[0].X, 0.5);
        screen.ScrollSideways(1_000_000);
        Assert.Equal(screen.SideScrollPixels, screen.SideOffsetPixels);
    }

    [Fact]
    public void FitWidth_KeepsTheZoomInTheOneLineLayout_AndSetZoomStaysInRange()
    {
        using var screen = OpenScreen(Band(8), EditorLayout.HorizontalLine);

        screen.SetFitsWidth(true);
        Assert.Equal(1, screen.Zoom);
        screen.SetZoom(5);
        Assert.Equal(2, screen.Zoom);
        Assert.False(screen.FitsWidth);
        screen.SetZoom(0.1);
        Assert.Equal(0.3, screen.Zoom);
    }

    [Fact]
    public void Zoom_MakesTheMusicBiggerOnScreen()
    {
        using var screen = OpenScreen(Band(40));
        using var normal = screen.Draw();
        double barsPerLine = screen.Placed[0].Line.LastBar - screen.Placed[0].Line.FirstBar + 1;

        screen.StepZoom(10);
        using var big = screen.Draw();

        Assert.Equal(2, screen.Zoom);
        Assert.True(screen.Placed[0].Line.LastBar - screen.Placed[0].Line.FirstBar + 1 < barsPerLine);
    }

    [Fact]
    public void OneLineLayout_DrawsAllBarsInViewOnOneLine()
    {
        using var screen = OpenScreen(Band(60), EditorLayout.HorizontalLine);

        using var bitmap = screen.Draw();

        var line = Assert.Single(screen.Placed).Line;
        Assert.Equal(0, line.FirstBar);
        Assert.True(line.Width * screen.DrawScale > AreaWidth);
    }

    [Fact]
    public void Tracks_ShowAllOrTheChosenOnes()
    {
        using var screen = OpenScreen(Band(8));
        Assert.Equal("Tracks: all 2", screen.TracksText);
        using var both = screen.Draw();
        double bothHeight = screen.Placed[0].Line.Height;

        screen.SetTracks([1]);
        using var one = screen.Draw();

        Assert.Equal("Tracks: 1 of 2", screen.TracksText);
        Assert.True(screen.Placed[0].Line.Height < bothHeight);
        screen.SetTracks([]);
        Assert.Equal([1], screen.ShownTracks);
        screen.SetTracks([0, 1]);
        Assert.Equal("Tracks: all 2", screen.TracksText);
    }

    [Fact]
    public void TrackAt_FindsTheTrackOfTheClickedStaff()
    {
        using var screen = OpenScreen(Band(8));
        using var bitmap = screen.Draw();
        var line = screen.Placed[0];
        foreach (var staff in line.Line.Staves.Where(spot => spot.Bar.MasterBar.Index == 0))
        {
            double x = line.X + ((staff.Box.X + (staff.Box.Width / 2)) * screen.DrawScale);
            double y = line.Y + ((staff.Box.Y + (staff.Box.Height / 2)) * screen.DrawScale);
            Assert.Equal((int)staff.Bar.Staff.Track.Index, screen.TrackAt(x, y));
        }

        Assert.Null(screen.TrackAt(2, 2));
    }

    [Fact]
    public void Colours_DrawTheNotesAndLinesInTheThemeColours()
    {
        var white = new SKColor(255, 255, 255, 255);
        using var screen = OpenScreen(Band(8));
        screen.SetColours(new EditorColours(white, new SKColor(255, 0, 0, 255)));

        using var bitmap = screen.Draw();

        var pixels = Enumerable.Range(0, bitmap.Height).SelectMany(y => Enumerable.Range(0, bitmap.Width).Select(x => bitmap.GetPixel(x, y))).ToList();
        Assert.Contains(pixels, pixel => pixel == white);
        Assert.Contains(pixels, pixel => pixel.Red > 200 && pixel.Green < 60 && pixel.Alpha == 255);
        Assert.DoesNotContain(pixels, pixel => pixel.Red < 40 && pixel.Green < 40 && pixel.Blue < 40 && pixel.Alpha == 255);
    }

    [Fact]
    public void DarkSheet_IsDrawnBehindTheLightNotes_OnlyWhereThePageIs()
    {
        var light = new SKColor(255, 255, 255, 255);
        var dark = new SKColor(43, 43, 43, 255);
        using var screen = OpenScreen(Band(8));
        screen.SetViewport(1600, AreaHeight, 1);
        screen.SetColours(new EditorColours(light, new SKColor(200, 200, 200, 255), dark));

        using var bitmap = screen.Draw();

        double sheetLeft = screen.Placed[0].X;
        double sheetRight = sheetLeft + (EditorSheet.WidthUnits * screen.DrawScale);
        Assert.Equal(dark, bitmap.GetPixel((int)sheetLeft + 2, AreaHeight - 2));
        Assert.Equal(dark, bitmap.GetPixel((int)sheetRight - 2, 2));
        Assert.Equal(0, bitmap.GetPixel(2, 2).Alpha);
        Assert.Equal(0, bitmap.GetPixel(1598, 2).Alpha);
        var onSheet = Enumerable.Range(0, AreaHeight).SelectMany(y => Enumerable.Range((int)sheetLeft, (int)(sheetRight - sheetLeft)).Select(x => bitmap.GetPixel(x, y))).ToList();
        Assert.Contains(onSheet, pixel => pixel == light);
    }

    [Fact]
    public void OneLineLayout_SheetFillsTheArea()
    {
        var dark = new SKColor(43, 43, 43, 255);
        using var screen = OpenScreen(Band(8), EditorLayout.HorizontalLine);
        screen.SetColours(new EditorColours(SKColors.White, SKColors.Gray, dark));

        using var bitmap = screen.Draw();

        Assert.Equal(dark, bitmap.GetPixel(1, 1));
        Assert.Equal(dark, bitmap.GetPixel(AreaWidth - 1, AreaHeight - 1));
    }

    [Fact]
    public void TheEditorsSizeAndColours_NeverReachExports()
    {
        using var screen = OpenScreen(Band(8));
        screen.SetColours(new EditorColours(SKColors.White, SKColors.Gray, new SKColor(43, 43, 43, 255)));
        using var bitmap = screen.Draw();

        var exportDefaults = GuitarProWizard.Core.Loading.ScoreReader.CreateAlphaTabSettings().Display;
        Assert.Equal(13, exportDefaults.Resources.EngravingSettings.TabLineSpacing);
        Assert.Equal([35.0, 35.0], exportDefaults.Padding);
        Assert.Equal(10, exportDefaults.SystemPaddingTop);
        Assert.Equal(1, exportDefaults.StretchForce);
    }

    [Fact]
    public void RepeatCountAndAlternateEndings_AreDrawn()
    {
        const string repeats = ":4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\ae 1 \\rc 3 3.6 3.6 3.6 3.6 | \\ae 2 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 |";
        const string plain = ":4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 | 5.6 5.6 5.6 5.6 |";
        using var with = OpenScreen("\\title \"R\" . \\track \"Guitar\" " + repeats);
        using var without = OpenScreen("\\title \"R\" . \\track \"Guitar\" " + plain);

        using var withBitmap = with.Draw();
        using var withoutBitmap = without.Draw();

        // The numbers and the bracket of the ending, and "x3", are ink the plain bars do not have above the staff.
        Assert.True(with.Placed[0].Line.Height > without.Placed[0].Line.Height);
    }

    [Fact]
    public void Apply_ShowsTheChangedLineAtOnceAndSettleDrawsTheRest()
    {
        using var screen = OpenScreen(Band(60));
        using var before = screen.Draw();
        var oldPictures = screen.Placed.Select(spot => spot.Line.Picture).ToList();
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];

        var result = screen.Apply(new TestEditCommand(0, 0, 1, beat => beat.Notes[0].Fret = 9, "Set fret 9"));
        using var after = screen.Draw();

        Assert.True(result.Success);
        Assert.Equal(9, note.Fret);
        Assert.NotSame(oldPictures[0], screen.Placed[0].Line.Picture);
        Assert.Same(oldPictures[1], screen.Placed[1].Line.Picture);
        Assert.True(screen.Settle());
        Assert.False(screen.Settle());
    }

    /// <summary>The probe for the speed target: an edit applied (changed line drawn again) and the whole area as pixels, 6 tracks, 300 bars, on 4 cores. Numbers go to the test output; no timing is asserted.</summary>
    [BudgetFact]
    [Trait("Category", "Budget")]
    [SupportedOSPlatform("windows")]
    public void Probe_EditToChangedPixelsOnFourCores()
    {
        var process = Process.GetCurrentProcess();
        var allCores = process.ProcessorAffinity;
        process.ProcessorAffinity = (IntPtr)FourCores;
        try
        {
            using var screen = OpenScreen(Band(ProbeBars, extraGuitars: 4));
            screen.SetTracks(Enumerable.Range(0, screen.Score.Tracks.Count));
            using var firstFrame = screen.Draw();
            var random = new Random(1);
            var times = new List<double>();
            var settleTimes = new List<double>();
            for (int edit = 0; edit <= ProbeEdits; edit++)
            {
                int bar = screen.Placed[random.Next(screen.Placed.Count)].Line.FirstBar;
                int fret = (edit * 3 % 12) + 1;
                var watch = Stopwatch.StartNew();
                screen.Apply(new TestEditCommand(0, bar, 1, beat => beat.Notes[0].Fret = fret, "Set fret"));
                using var frame = screen.Draw();
                double milliseconds = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                screen.Settle();
                if (edit > 0)
                {
                    times.Add(milliseconds);
                    settleTimes.Add(watch.Elapsed.TotalMilliseconds);
                }
            }

            output.WriteLine($"{screen.Score.Tracks.Count} tracks, {screen.Score.MasterBars.Count} bars, {screen.Placed.Count} lines in view, {ProbeEdits} edits, affinity 0x{FourCores:X}");
            output.WriteLine($"edit applied to changed pixels ms: median {Median(times):F1}, worst {times.Max():F1}");
            output.WriteLine($"settling the whole window after it ms: median {Median(settleTimes):F1}, worst {settleTimes.Max():F1}");
        }
        finally
        {
            process.ProcessorAffinity = allCores;
        }
    }

    [Fact]
    public void FretNumbers_AreAtLeast12PixelsAt100Percent()
    {
        var settings = GuitarProWizard.Core.Loading.ScoreReader.CreateAlphaTabSettings();

        Assert.True(settings.Display.Resources.TablatureFont.Size >= 12);
    }

    [Fact]
    public void MovingATrack_MovesItsShownFlagWithIt_AndItsUndoBringsItBack()
    {
        using var screen = OpenScreen(Band(2, extraGuitars: 1));
        screen.SetTracks([0, 1]);
        screen.ActiveTrack = 1;

        screen.Apply(new MoveTrackCommand(1, 1));
        Assert.Equal([0, 2], screen.ShownTracks);

        screen.Undo();
        Assert.Equal([0, 1], screen.ShownTracks);
    }

    [Fact]
    public void ChoosingAHiddenTrack_ShowsItAgain()
    {
        using var screen = OpenScreen(Band(2));
        screen.SetTracks([0]);

        screen.ActiveTrack = 1;

        Assert.Equal([0, 1], screen.ShownTracks);
        Assert.Equal(1, screen.Cursor.Track);
    }

    [Fact]
    public void TrackKeys_ShowAHiddenTrackTheCursorGoesTo()
    {
        using var screen = OpenScreen(Band(2));
        screen.SetTracks([0]);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));

        keys.Do(EditorKeys.All.First(row => row.Action == EditorAction.NextTrack), "Down");

        Assert.Equal([0, 1], screen.ShownTracks);
    }

    // The first bar of the one-line layout that starts right of the area.
    private static int FirstBarPastTheRightEdge(EditorScreen screen)
    {
        var spot = Assert.Single(screen.Placed);
        return spot.Line.Bars.Where(bar => spot.X + (bar.Box.X * screen.DrawScale) > AreaWidth).Min(bar => bar.Bar);
    }

    private static void AssertBarIsInTheArea(EditorScreen screen, int bar)
    {
        var spot = Assert.Single(screen.Placed);
        var box = Assert.Single(spot.Line.Bars, candidate => candidate.Bar == bar).Box;
        Assert.InRange(spot.X + (box.X * screen.DrawScale), 0, AreaWidth);
        Assert.InRange(spot.X + ((box.X + box.Width) * screen.DrawScale), 0, AreaWidth);
    }

    [Fact]
    public void LineView_ShowCursor_ScrollsToABarRightOfTheArea()
    {
        using var screen = OpenScreen(Band(60), EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        int bar = FirstBarPastTheRightEdge(screen);
        screen.Cursor.GoToBar(bar);

        Assert.True(screen.ShowCursor());
        screen.Draw().Dispose();

        AssertBarIsInTheArea(screen, bar);
    }

    [Fact]
    public void LineView_Follow_ScrollsToABarRightOfTheArea()
    {
        using var screen = OpenScreen(Band(60), EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        int bar = FirstBarPastTheRightEdge(screen);
        var transport = new EditorTransport(screen);
        transport.Begin();
        screen.Cursor.GoToBar(bar);

        Assert.True(transport.Follow());
        screen.Draw().Dispose();

        AssertBarIsInTheArea(screen, bar);
    }

    [Fact]
    public void LineView_ACursorOnABarThatIsSeen_DoesNotMoveTheMusic()
    {
        using var screen = OpenScreen(Band(60), EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        screen.Cursor.GoToBar(1);

        Assert.False(screen.ShowCursor());
        Assert.Equal(0, screen.FirstBar);
    }

    [Fact]
    public void LineView_BarsInView_CountsOnlyTheBarsInTheArea()
    {
        using var screen = OpenScreen(Band(60), EditorLayout.HorizontalLine);
        screen.Draw().Dispose();
        int firstPast = FirstBarPastTheRightEdge(screen);

        Assert.InRange(screen.BarsInView, 1, firstPast);
    }

    [Fact]
    public void PageView_ALineHigherThanTheArea_IsNotLeftForItsLastBar()
    {
        using var screen = OpenScreen(Band(20, extraGuitars: 7));
        screen.Draw().Dispose();
        var first = Assert.Single(screen.Placed).Line;
        Assert.True(first.Height * screen.DrawScale > AreaHeight);
        screen.Cursor.GoToBar(first.LastBar);

        Assert.False(screen.ShowCursor());
        Assert.Equal(0, screen.FirstBar);
    }


    // ----- A line higher than the area (nine tracks) -----

    private static EditorScreen OpenTallScreen(EditorLayout layout = EditorLayout.Page)
    {
        var screen = OpenScreen(Band(20, extraGuitars: 7), layout);
        screen.Draw().Dispose();
        return screen;
    }

    /// <summary>Top and bottom of the track's staves in the line, in the window's pixels.</summary>
    private static (double Top, double Bottom) StaffSpan(EditorScreen screen, PlacedLine spot, int track)
    {
        var boxes = spot.Line.Staves.Where(staff => staff.Bar.Staff.Track.Index == track).Select(staff => staff.Box).ToList();
        return (spot.Y + (boxes.Min(box => box.Y) * screen.DrawScale), spot.Y + (boxes.Max(box => box.Y + box.Height) * screen.DrawScale));
    }

    private static IEnumerable<int> TracksFullyShown(EditorScreen screen, PlacedLine spot) =>
        screen.ShownTracks.Where(track => StaffSpan(screen, spot, track) is var (top, bottom) && top >= 0 && bottom <= screen.HeightPixels);

    [Fact]
    public void PageView_ScrollingATallLine_ShowsEveryTrackBeforeTheNextLine_AndTheWayBack()
    {
        using var screen = OpenTallScreen();
        var seen = new HashSet<int>();
        for (int step = 0; step < 10 && screen.FirstBar == 0; step++)
        {
            seen.UnionWith(TracksFullyShown(screen, screen.Placed[0]));
            screen.ScrollLines(1);
            screen.Draw().Dispose();
        }

        Assert.Equal(screen.ShownTracks, seen.Order());
        Assert.True(screen.FirstBar > 0);
        Assert.Contains(0, TracksFullyShown(screen, screen.Placed[0]));

        screen.ScrollLines(-1);
        screen.Draw().Dispose();

        Assert.Equal(0, screen.FirstBar);
        Assert.Contains(screen.ShownTracks[^1], TracksFullyShown(screen, screen.Placed[0]));
    }

    [Theory]
    [InlineData(EditorLayout.Page)]
    [InlineData(EditorLayout.HorizontalLine)]
    public void ChoosingTheLastTrackOfATallLine_ScrollsToItsStaff_AndAClickFindsIt(EditorLayout layout)
    {
        using var screen = OpenTallScreen(layout);
        int last = screen.ShownTracks[^1];
        screen.ActiveTrack = last;

        Assert.True(screen.ShowCursor());
        screen.Draw().Dispose();

        var spot = screen.Placed[0];
        Assert.Contains(last, TracksFullyShown(screen, spot));
        // One staff box: between the notation and the tab of a track there is no staff to click.
        var box = spot.Line.Staves.First(staff => staff.Bar.Staff.Track.Index == last).Box;
        Assert.Equal(last, screen.TrackAt(spot.X + ((box.X + (box.Width / 2)) * screen.DrawScale), spot.Y + ((box.Y + (box.Height / 2)) * screen.DrawScale)));
        Assert.False(screen.ShowCursor());
    }

    [Fact]
    public void LineView_TheUprightScroll_StaysWhileTheWheelGoesAlongTheBars()
    {
        using var screen = OpenTallScreen(EditorLayout.HorizontalLine);
        Assert.True(screen.TopScrollPixels > 0);
        screen.ScrollInsideLine(100);

        screen.ScrollLines(1);
        screen.Draw().Dispose();

        Assert.True(screen.FirstBar > 0);
        Assert.Equal(100, screen.TopOffsetPixels);
    }

    [Fact]
    public void ALineThatFits_HasNothingToScrollInside_AndTheWheelGoesToTheNextLine()
    {
        using var screen = OpenScreen(Band(60));
        screen.Draw().Dispose();
        int second = screen.Placed[1].Line.FirstBar;
        Assert.Equal(0, screen.TopScrollPixels);

        screen.ScrollLines(1);

        Assert.Equal(second, screen.FirstBar);
        Assert.Equal(0, screen.TopOffsetPixels);
    }

    [Fact]
    public void AnAreaLowerThanOneStaff_DoesNotMoveAgainOnceTheStaffsTopIsShown()
    {
        using var screen = OpenTallScreen();
        screen.SetViewport(AreaWidth, 30, 1);
        screen.ActiveTrack = screen.ShownTracks[^1];
        screen.ShowCursor();
        screen.Draw().Dispose();

        Assert.False(screen.ShowCursor());
    }

    [Fact]
    public void PageView_ACursorInALineOfWhichOnlyTheTopShows_Scrolls()
    {
        using var screen = OpenScreen(Band(60));
        screen.Draw().Dispose();
        var second = screen.Placed[1];
        screen.SetViewport(AreaWidth, (int)second.Y + 20, 1);
        screen.Draw().Dispose();
        screen.Cursor.GoToBar(second.Line.FirstBar);
        screen.ActiveTrack = screen.ShownTracks[^1];

        Assert.True(screen.ShowCursor());
        screen.Draw().Dispose();

        var spot = screen.Placed.First(candidate => candidate.Line.FirstBar == second.Line.FirstBar);
        Assert.Contains(screen.ShownTracks[^1], TracksFullyShown(screen, spot));
    }
    // A fret typed at the start of the bar, as the window types it.
    private static void TypeAFret(EditorScreen screen, int bar)
    {
        screen.Cursor.GoToBar(bar);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        Assert.True(keys.Do(EditorKeys.Find("D7", false, false)!, "D7").Success);
        screen.ShowCursor();
        screen.Draw().Dispose();
    }

    // What the window does after Undo, Redo and a voice key: it asks for the cursor before anything is drawn again.
    private static void AssertStaysAndShows(EditorScreen screen, int bar)
    {
        screen.ShowCursor();
        Assert.Equal(0, screen.FirstBar);
        screen.Draw().Dispose();
        Assert.Contains(screen.Placed, spot => bar >= spot.Line.FirstBar && bar <= spot.Line.LastBar);
    }

    [Theory]
    [InlineData(EditorLayout.Page)]
    [InlineData(EditorLayout.HorizontalLine)]
    public void UndoAndRedo_OfAChangeInView_DoNotMoveTheMusic(EditorLayout layout)
    {
        using var screen = OpenScreen(Band(60), layout);
        screen.Draw().Dispose();
        TypeAFret(screen, 1);

        Assert.True(screen.Undo().Success);
        AssertStaysAndShows(screen, 1);
        Assert.True(screen.Redo().Success);
        AssertStaysAndShows(screen, 1);
    }

    [Fact]
    public void ThreeUndosInARow_DoNotMoveTheMusic()
    {
        using var screen = OpenScreen(Band(60));
        screen.Draw().Dispose();
        TypeAFret(screen, 1);
        TypeAFret(screen, 1);
        TypeAFret(screen, 1);

        for (int step = 0; step < 3; step++)
        {
            Assert.True(screen.Undo().Success);
            AssertStaysAndShows(screen, 1);
        }
    }

    [Fact]
    public void Undo_OfAChangeInTheSecondLine_DoesNotMoveThatLineToTheTop()
    {
        using var screen = OpenScreen(Band(60));
        screen.Draw().Dispose();
        int bar = screen.Placed[1].Line.FirstBar + 1;
        TypeAFret(screen, bar);

        Assert.True(screen.Undo().Success);

        AssertStaysAndShows(screen, bar);
    }

    [Fact]
    public void AnotherVoiceWithEditOneVoiceOn_DoesNotMoveTheMusic()
    {
        using var screen = OpenScreen(Band(60));
        screen.SetEditOneVoice(true);
        screen.Draw().Dispose();
        screen.Cursor.GoToBar(1);

        screen.Cursor.SetVoice(2);

        AssertStaysAndShows(screen, 1);
    }

    // ----- The cursor and the selection stay with their track (R4-U04-001) -----

    private const string FourTracks =
        "\\title \"T\" . \\track \"A\" :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | 2.6 2.6 2.6 2.6 | "
        + "\\track \"C\" :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 | \\track \"D\" :4 4.6 4.6 4.6 4.6 | 4.6 4.6 4.6 4.6 |";

    // The cursor is on the second beat of track C, and its first two notes are selected.
    private static EditorScreen OpenInTrackC()
    {
        var screen = OpenScreen(FourTracks);
        screen.ActiveTrack = 2;
        screen.Cursor.NextBeat();
        var beats = screen.Score.Tracks[2].Staves[0].Bars[0].Voices[0].Beats;
        screen.Selection.SelectNotes([beats[0].Notes[0], beats[1].Notes[0]]);
        return screen;
    }

    private static void AssertCursorIn(EditorScreen screen, string track, int index)
    {
        Assert.Equal((index, track), (screen.Cursor.Track, screen.Score.Tracks[screen.Cursor.Track].Name));
        Assert.Equal((0, 1), (screen.Cursor.Bar, screen.Cursor.Beat));
    }

    private static void AssertSelectionIn(EditorScreen screen, string track) =>
        Assert.Equal([track, track], screen.Selection.Items.Select(item => screen.Score.Tracks[item.Position.Track].Name));

    [Fact]
    public void MoveUpTwice_TakesTheTrackUpTwoPlaces_AndUndoAndRedoKeepTheCursorAndTheSelectionInIt()
    {
        using var screen = OpenInTrackC();

        Assert.True(screen.Apply(new MoveTrackCommand(screen.Cursor.Track, -1)).Success);
        AssertCursorIn(screen, "C", 1);
        AssertSelectionIn(screen, "C");
        Assert.True(screen.Apply(new MoveTrackCommand(screen.Cursor.Track, -1)).Success);
        AssertCursorIn(screen, "C", 0);
        AssertSelectionIn(screen, "C");

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        AssertCursorIn(screen, "C", 2);
        AssertSelectionIn(screen, "C");

        Assert.True(screen.Redo().Success);
        AssertCursorIn(screen, "C", 1);
        AssertSelectionIn(screen, "C");
        Assert.True(screen.Redo().Success);
        AssertCursorIn(screen, "C", 0);
        AssertSelectionIn(screen, "C");
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, 3)]
    public void MovingATrackPastAHiddenNeighbour_KeepsTheCursorAndTheSelectionInIt(int steps, int newPlace)
    {
        using var screen = OpenInTrackC();
        screen.SetTracks([0, 2]);

        Assert.True(screen.Apply(new MoveTrackCommand(2, steps)).Success);

        AssertCursorIn(screen, "C", newPlace);
        AssertSelectionIn(screen, "C");
        Assert.Contains(newPlace, screen.ShownTracks);
    }

    [Fact]
    public void DeletingOrDuplicatingAnEarlierTrack_KeepsTheCursorAndTheSelection_AlsoThroughItsUndo()
    {
        using var screen = OpenInTrackC();

        foreach (var (command, newPlace) in new (IEditCommand, int)[] { (new DeleteTrackCommand(0), 1), (new DuplicateTrackCommand(0), 3) })
        {
            Assert.True(screen.Apply(command).Success);
            AssertCursorIn(screen, "C", newPlace);
            AssertSelectionIn(screen, "C");

            Assert.True(screen.Undo().Success);
            AssertCursorIn(screen, "C", 2);
            AssertSelectionIn(screen, "C");
        }
    }

    [Fact]
    public void DeletingTheSelectionsOwnTrack_EmptiesIt_LeavesTheCursorAtItsPlace_AndUndoGivesItBack()
    {
        using var screen = OpenInTrackC();
        var selected = screen.Selection.Items;

        Assert.True(screen.Apply(new DeleteTrackCommand(2)).Success);

        Assert.True(screen.Selection.IsEmpty);
        AssertCursorIn(screen, "D", 2);
        Assert.True(screen.Undo().Success);
        Assert.Equal(selected, screen.Selection.Items);
    }

    [Fact]
    public void MovingAPianoTrack_KeepsTheCursorAndTheSelectionInItsLowerStaff()
    {
        var song = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"Piano\" \\instrument 0 :4 c5 c3 e4 g2 | \\track \"Bass\" :4 1.6 1.6 1.6 1.6 |");
        Assert.True(new SetStavesCommand(0, true).Apply(song).Success);
        using var screen = LowerStaffSongs.Open(song);
        LowerStaffSongs.GoLower(screen, beat: 1);
        screen.Selection.SelectNote(LowerStaffSongs.BeatAt(screen, LowerStaffSongs.Lower, 0, 1).Notes[0]);
        var selected = Assert.Single(screen.Selection.Items);

        Assert.True(screen.Apply(new MoveTrackCommand(0, 1)).Success);

        Assert.Equal((1, LowerStaffSongs.Lower, 1), (screen.Cursor.Track, screen.Cursor.StaffIndex, screen.Cursor.Beat));
        Assert.Equal(selected with { Position = selected.Position with { Track = 1 } }, Assert.Single(screen.Selection.Items));
    }

    [Fact]
    public void InsertBarAndDeleteBar_WithoutARoll_KeepTheSelectionOnTheSameNote_AlsoThroughUndoAndRedo()
    {
        using var screen = OpenScreen(Band(6));
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[2].Voices[0].Beats[1].Notes[0]);

        Assert.True(screen.Apply(new InsertBarsCommand(1, 2)).Success);
        Assert.Equal(4, Assert.Single(screen.Selection.Items).Position.Bar);
        Assert.True(screen.Undo().Success);
        Assert.Equal(2, Assert.Single(screen.Selection.Items).Position.Bar);
        Assert.True(screen.Redo().Success);
        Assert.Equal(4, Assert.Single(screen.Selection.Items).Position.Bar);
        Assert.True(screen.Apply(new DeleteBarsCommand(0, 0)).Success);
        Assert.Equal(3, Assert.Single(screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void DeletingTheSelectedBars_LeavesNothingSelected_SoNoOtherBarsGoWithTheNextDelete()
    {
        using var screen = OpenScreen(Band(8));
        screen.Selection.SelectBars(screen.Score, 0, 0, 4, 5);

        Assert.True(screen.Apply(new DeleteBarsCommand(4, 5)).Success);

        Assert.Equal(6, screen.Score.MasterBars.Count);
        Assert.True(screen.Selection.IsEmpty);
    }

    [Fact]
    public void FortyThousandSelectedBeats_AreKeptThroughAnEditAndAnInsertedBar_EachInUnderASecond()
    {
        const int Bars = 2500;
        string bar = ":16 " + string.Join(" ", Enumerable.Repeat("0.6", 16)) + " |";
        using var screen = OpenScreen("\\track \"A\" " + string.Join(" ", Enumerable.Repeat(bar, Bars)));
        screen.Selection.SelectSong(screen.Score);
        var selected = screen.Selection.Items;
        var pushed = selected.Select(item => item with { Position = item.Position with { Bar = item.Position.Bar + 1 } }).ToList();
        Assert.Equal(40000, selected.Count);

        // The best of three: another program at work on the PC must not decide.
        double edit = double.MaxValue;
        double insert = double.MaxValue;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            var watch = Stopwatch.StartNew();
            Assert.True(screen.Apply(new SetTrackNameCommand(0, $"B{attempt}", "")).Success);
            edit = Math.Min(edit, watch.Elapsed.TotalSeconds);
            Assert.Equal(selected, screen.Selection.Items);

            watch.Restart();
            Assert.True(screen.Apply(new InsertBarsCommand(0, 1)).Success);
            insert = Math.Min(insert, watch.Elapsed.TotalSeconds);
            Assert.Equal(pushed, screen.Selection.Items);
            Assert.True(screen.Undo().Success);
        }

        output.WriteLine($"40,000 selected beats: rename {edit * 1000:F0} ms, insert bar {insert * 1000:F0} ms");
        Assert.InRange(edit, 0, 1);
        Assert.InRange(insert, 0, 1);
    }

    // ----- The lines below a changed one show the song's own bars (R15-S08-001, R15-S07-001) -----

    private const int TallAreaHeight = 3000;

    // Bars that all differ, four to a line.
    private static AlphaTab.Model.Score DifferentBars(int barCount = 24)
    {
        var bars = Enumerable.Range(0, barCount).Select(bar => $":4 {bar % 12}.6 {(bar + 3) % 12}.5 {(bar / 12) + 1}.4 {bar % 5}.3");
        var score = TestSongs.FromAlphaTex("\\title \"Lines\" . \\track \"Guitar\" " + string.Join(" | ", bars));
        Assert.True(new BarsPerLineCommand(4).Apply(score).Success);
        return score;
    }

    private static EditorScreen OpenTall(AlphaTab.Model.Score score)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, TallAreaHeight, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static void ApplyAndSettle(EditorScreen screen, IEditCommand command)
    {
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
        screen.Draw().Dispose();
        screen.Settle();
        screen.Draw().Dispose();
    }

    private static void AssertLineHoldsTheSongsBars(EditorScreen screen, EditorLine line)
    {
        var bars = screen.Score.Tracks[0].Staves[0].Bars.Skip(line.FirstBar).Take(line.LastBar - line.FirstBar + 1);
        Assert.Equal(bars, line.Staves.Select(staff => staff.Bar).Distinct());
    }

    private static byte[] Pixels(EditorLine line)
    {
        using var bitmap = EditorTestParts.Bitmap(line, 1);
        return bitmap.Bytes;
    }

    // What has to stand before the change, and the change.
    private static (IEditCommand[] Before, IEditCommand Change) BarChange(string name)
    {
        var sharps = new GuitarProWizard.Core.Pitch.MusicalKey(2, 2);
        var barThree = Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 3, 0, beat), null)).ToList();
        var fourBars = Enumerable.Range(4, 4).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null)).ToList();
        return name switch
        {
            "delete" => ([], new DeleteBarsCommand(4, 11)),
            "insert" => ([], new InsertBarsCommand(5, 1)),
            "join" => ([], new JoinBarsCommand(5, 6)),
            "split" => ([], new SplitBarCommand(new BeatPosition(0, 0, 5, 0, 2))),
            "duplicate" => ([new SetSectionCommand(4, new SectionMarker("A", "Verse")), new SetSectionCommand(8, new SectionMarker("B", "Chorus"))], new DuplicateSectionCommand(4)),
            "arrange" => ([], new ArrangeIntoBarsCommand(fourBars)),
            "loudness" => ([new DynamicCommand([barThree[0]], AlphaTab.Model.DynamicValue.P)], new DeleteSelectionCommand(barThree)),
            _ => ([new KeySignatureCommand(4, sharps)], new KeySignatureCommand(2, sharps)),
        };
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("insert")]
    [InlineData("join")]
    [InlineData("split")]
    [InlineData("duplicate")]
    [InlineData("arrange")]
    [InlineData("loudness")]
    [InlineData("key")]
    public void AfterAChange_TheLinesBelowShowTheSongAsItIsNow(string name)
    {
        var score = DifferentBars();
        var (before, change) = BarChange(name);
        Assert.All(before, command => Assert.True(command.Apply(score).Success));
        if (name == "arrange")
        {
            // A bar that holds more than its time signature allows: arranging needs one bar more.
            score.MasterBars[5].TimeSignatureNumerator = 3;
        }

        using var screen = OpenTall(score);
        int barsBefore = score.MasterBars.Count;

        ApplyAndSettle(screen, change);

        Assert.True(name != "arrange" || score.MasterBars.Count == barsBefore + 1);
        using var fresh = OpenTall(score);
        Assert.Equal(fresh.Placed.Select(spot => (spot.Line.FirstBar, spot.Line.LastBar)), screen.Placed.Select(spot => (spot.Line.FirstBar, spot.Line.LastBar)));
        Assert.All(screen.Placed, spot => AssertLineHoldsTheSongsBars(screen, spot.Line));
        Assert.All(screen.Placed.Zip(fresh.Placed).Skip(1), pair =>
            Assert.True(Pixels(pair.First.Line).SequenceEqual(Pixels(pair.Second.Line)), $"The line from bar {pair.First.Line.FirstBar + 1} is out of date."));
    }

    [Fact]
    public void AfterDeletedBars_AFretTypedAtAClickInLine3_ChangesTheNoteSeenThere()
    {
        using var screen = OpenTall(DifferentBars());
        ApplyAndSettle(screen, new DeleteBarsCommand(4, 11));
        var line = screen.Placed[2];
        var seen = line.Line.Notes.First(spot => spot.Kind == StaffKind.Tab);
        var mouse = new EditorMouse(screen);

        mouse.Press(line.X + ((seen.Box.X + (seen.Box.Width / 2)) * screen.DrawScale), line.Y + ((seen.Box.Y + (seen.Box.Height / 2)) * screen.DrawScale), false, false);
        mouse.Release();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        Assert.True(keys.Do(EditorKeys.Find("D7", false, false)!, "D7").Success);

        Assert.Equal(7, seen.Note.Fret);
    }

    [Fact]
    public void LineView_BarsDeletedBeforeTheWindow_LeaveTheSongsOwnBarsOnTheLine()
    {
        using var screen = OpenTall(DifferentBars(60));
        screen.SetLayout(EditorLayout.HorizontalLine);
        screen.ScrollToBar(8);
        screen.Draw().Dispose();

        ApplyAndSettle(screen, new DeleteBarsCommand(0, 3));

        var line = Assert.Single(screen.Placed).Line;
        Assert.Equal(8, line.FirstBar);
        AssertLineHoldsTheSongsBars(screen, line);
    }

    private static double Median(List<double> times) => times.Order().ElementAt(times.Count / 2);

    [Fact]
    public void PageView_AFarJumpAndALineUpAfterAnUndo_DoNotDrawTheSongUpToThere_AndNoBarIsSkipped()
    {
        using var screen = OpenScreen(Band(1000));
        using var first = screen.Draw();
        int probes = screen.LineProbes;
        screen.Cursor.GoToBar(900);
        screen.ShowCursor();
        using var far = screen.Draw();
        Assert.InRange(screen.LineProbes - probes, 0, 3);
        Assert.InRange(900, screen.Placed[0].Line.FirstBar, screen.Placed[^1].Line.LastBar);

        Assert.True(screen.Apply(new InsertBarsCommand(900, 1)).Success);
        Assert.True(screen.Undo().Success);
        using var undone = screen.Draw();
        probes = screen.LineProbes;
        screen.ScrollLines(-1);
        Assert.InRange(screen.LineProbes - probes, 0, 3);

        for (int line = 0; line < 8; line++)
        {
            int below = screen.FirstBar;
            screen.ScrollLines(-1);
            using var up = screen.Draw();
            Assert.True(screen.FirstBar < below);
            Assert.True(screen.Placed[0].Line.LastBar >= below - 1);
        }
    }

    private const string FiveTracks = "\\title \"Shown\" . \\track \"A\" :1 3.6 | \\track \"B\" :1 3.6 | \\track \"C\" :1 3.6 | \\track \"D\" :1 3.6 | \\track \"E\" :1 3.6 |";

    private static EditorScreen OpenWithTwoAndFiveShown()
    {
        var screen = OpenScreen(FiveTracks);
        screen.SetTickedTracks([1, 4]);
        return screen;
    }

    // With Mute hidden tracks on, the silent tracks are the hidden ones.
    private static void AssertShown(EditorScreen screen, int[] shown)
    {
        Assert.Equal(shown, screen.ShownTracks);
        using var transport = new EditorTransport(screen) { MutesHiddenTracks = true };
        var hidden = Enumerable.Range(0, screen.Score.Tracks.Count).Except(shown);
        Assert.Equal(PlaybackMix.SilentChunks(hidden), transport.SilentChunks());
    }

    [Fact]
    public void DuplicateTrack_ShowsTheCopy_AndKeepsTheHiddenTracksHidden_ThroughUndoAndRedo()
    {
        var screen = OpenWithTwoAndFiveShown();

        Assert.True(screen.Apply(new DuplicateTrackCommand(1)).Success);
        AssertShown(screen, [1, 2, 5]);
        Assert.True(screen.Undo().Success);
        AssertShown(screen, [1, 4]);
        Assert.True(screen.Redo().Success);
        AssertShown(screen, [1, 2, 5]);
    }

    [Fact]
    public void DeleteTrack_AndItsUndo_ShowTheTrackThatComesBack_AndNoOther()
    {
        var screen = OpenWithTwoAndFiveShown();

        Assert.True(screen.Apply(new DeleteTrackCommand(0)).Success);
        AssertShown(screen, [0, 3]);
        Assert.True(screen.Undo().Success);
        AssertShown(screen, [0, 1, 4]);
    }

    [Fact]
    public void AddTrack_ShowsTheNewTrackToo()
    {
        var screen = OpenWithTwoAndFiveShown();

        Assert.True(screen.Apply(new AddTrackCommand(InstrumentFamily.Guitars, 29, "Lead")).Success);

        AssertShown(screen, [1, 4, 5]);
    }

    [Fact]
    public void DeletingTheOnlyShownTrack_ShowsAllTracks()
    {
        var screen = OpenScreen(FiveTracks);
        screen.SetTickedTracks([1]);

        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);

        AssertShown(screen, [0, 1, 2, 3]);
    }

    [Fact]
    public void MovingATrackUpAndDown_KeepsTheShownTracks()
    {
        var screen = OpenWithTwoAndFiveShown();

        Assert.True(screen.Apply(new MoveTrackCommand(1, -1)).Success);
        AssertShown(screen, [0, 4]);
        Assert.True(screen.Apply(new MoveTrackCommand(0, 1)).Success);
        AssertShown(screen, [1, 4]);
    }

    [Fact]
    public void CursorAndSelection_StayOnTheirTrack_WhenATrackBeforeItIsDuplicatedAndUndone()
    {
        var screen = OpenWithTwoAndFiveShown();
        screen.ActiveTrack = 4;
        screen.Selection.SelectBeat(screen.Score.Tracks[4].Staves[0].Bars[0].Voices[0].Beats[0]);

        Assert.True(screen.Apply(new DuplicateTrackCommand(1)).Success);
        AssertCursorAndSelectionIn(screen, 5);
        AssertShown(screen, [1, 2, 5]);
        Assert.True(screen.Undo().Success);
        AssertCursorAndSelectionIn(screen, 4);
    }

    private static void AssertCursorAndSelectionIn(EditorScreen screen, int trackE)
    {
        Assert.Equal((trackE, "E"), (screen.Cursor.Track, screen.Score.Tracks[screen.Cursor.Track].Name));
        Assert.Equal(trackE, Assert.Single(screen.Selection.Items).Position.Track);
    }

    [Fact]
    public void DeletingTheCursorsTrack_DoesNotPutTheCursorInAHiddenTrack()
    {
        var screen = OpenWithTwoAndFiveShown();
        screen.ActiveTrack = 1;

        Assert.True(screen.Apply(new DeleteTrackCommand(1)).Success);
        screen.ShowCursor();

        Assert.Equal(3, screen.Cursor.Track);
        AssertShown(screen, [3]);
    }

    [Fact]
    public void TheWindowsTrackList_IsFilledFromTheShownTracks_AndNoLongerShowsAll()
    {
        string source = AppSource.File("ViewModels", "EditorViewModel.cs");
        int start = source.IndexOf("private void RefreshTrackChoices()", StringComparison.Ordinal);
        string method = source[start..source.IndexOf("private static string TitleOf", start, StringComparison.Ordinal)];

        Assert.DoesNotContain("SetTracks", method);
        Assert.Contains("ShowTrackStates();\n        UpdateSilentTracks();\n        Redraw();", method);
    }

    /// <summary>The first point of the window, row by row, where a click finds a note.</summary>
    private static (double X, double Y) FirstNotePoint(EditorScreen screen)
    {
        for (int y = 0; y < screen.HeightPixels; y += 3)
        {
            for (int x = 0; x < screen.WidthPixels; x += 3)
            {
                if (screen.HitAt(x, y) is { Note: not null })
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No note is drawn.");
    }

    [Fact]
    public void TheSameSizeAtAnotherScaling_MakesANewPicture_AndAClickFindsTheNoteAtItsNewPlace()
    {
        using var screen = OpenScreen(Band(4));
        screen.Draw().Dispose();
        var before = FirstNotePoint(screen);

        screen.SetViewport(AreaWidth, AreaHeight, 2);
        screen.Draw().Dispose();
        var after = FirstNotePoint(screen);

        Assert.NotEqual(before, after);
        Assert.NotNull(screen.HitAt(after.X, after.Y)!.Note);
    }
}
