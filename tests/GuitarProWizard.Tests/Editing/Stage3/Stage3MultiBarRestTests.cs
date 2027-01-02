using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-MBREST: View, Multi-bar rests draws two or more empty bars as one number over a thick bar (the Editor only: the sheets keep their own setting and a Guitar
/// Pro save is unchanged, nothing is stored in the song). A run breaks at a marker, a section name, a time change or a repeat; the rest opens bar by bar while the cursor is
/// in it. The break at a bar chosen by hand is not stored by a Guitar Pro file (LAY-051 part) and is not built.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3MultiBarRestTests
{
    private const double PageWidth = 1200;
    private const string FullBar = ":4 5.6 6.6 7.6 8.6 |";
    private const string EmptyBar = "r.1 |";

    // Bar 1 notes, bars 2 to 5 empty, bar 6 notes, bar 7 empty, bar 8 notes.
    private static readonly string FourEmptyBars = $"\\title \"T\" . \\track \"G\" {FullBar} {string.Concat(Enumerable.Repeat(EmptyBar + " ", 4))}{FullBar} {EmptyBar} {FullBar}";

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    private static IReadOnlyList<Track> Tracks(Score score) => [.. score.Tracks];

    private static List<(int First, int Last)> Runs(Score score) => MultiBarRestRuns.Runs(score, Tracks(score), 0, score.MasterBars.Count - 1);

    private static int BarsDrawn(Score score, Func<int>? openAt)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, openMultiBarRestAt: openAt);
        var lines = page.DrawWindow(0, score.MasterBars.Count);
        Assert.Equal(score.MasterBars.Count - 1, lines.Max(line => line.LastBar));
        return lines.Sum(line => line.Bars.Count);
    }

    [Fact]
    public void TwoOrMoreEmptyBars_AreOneRun_AndASingleEmptyBarIsNot()
    {
        var score = Song(FourEmptyBars);

        Assert.Equal([(1, 4)], Runs(score));
    }

    /// <summary>The song with signs on these bars, loaded as from a file: the marked bars hold nothing, or a rest.</summary>
    private static Score Signs(string bars, bool holdsRests, params (int Bar, SimileMark Mark)[] signs)
    {
        var score = Song($"\\title \"T\" . \\track \"G\" {bars}");
        foreach (var (bar, mark) in signs)
        {
            var marked = score.Tracks[0].Staves[0].Bars[bar];
            marked.SimileMark = mark;
            if (!holdsRests)
            {
                marked.Voices[0].Beats.Clear();
            }
        }

        return TestSongs.RoundTrip(score);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BarsThatRepeatNotesByASign_AreNoMultiBarRest(bool holdsRests)
    {
        var oneBar = Signs($"{FullBar} {EmptyBar} {EmptyBar} {EmptyBar} {FullBar}", holdsRests,
            (1, SimileMark.Simple), (2, SimileMark.Simple), (3, SimileMark.Simple));
        var twoBars = Signs($"{FullBar} {FullBar} {EmptyBar} {EmptyBar} {EmptyBar} {EmptyBar} {FullBar}", holdsRests,
            (2, SimileMark.FirstOfDouble), (3, SimileMark.SecondOfDouble), (4, SimileMark.FirstOfDouble), (5, SimileMark.SecondOfDouble));

        foreach (var score in new[] { oneBar, twoBars })
        {
            var bars = score.Tracks[0].Staves[0].Bars;
            var before = bars.Select(bar => (bar.IsEmpty, bar.IsRestOnly)).ToList();

            Assert.Empty(Runs(score));
            Assert.Equal(score.MasterBars.Count, BarsDrawn(score, () => 0));
            Assert.Equal(before, bars.Select(bar => (bar.IsEmpty, bar.IsRestOnly)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARestRepeatedByASign_StaysInTheMultiBarRest(bool holdsRests)
    {
        var score = Signs($"{EmptyBar} {EmptyBar} {EmptyBar} {FullBar}", holdsRests, (1, SimileMark.Simple), (2, SimileMark.Simple));

        Assert.Equal([(0, 2)], Runs(score));
    }

    [Fact]
    public void BarsCountedAsMusicForADrawing_AreAsBeforeAfterwards()
    {
        var score = Signs($"{FullBar} {EmptyBar} {EmptyBar}", holdsRests: false, (1, SimileMark.Simple), (2, SimileMark.Simple));
        var bars = score.Tracks[0].Staves[0].Bars;
        var before = bars.Select(bar => (bar.IsEmpty, bar.IsRestOnly)).ToList();

        var putBack = SimileRests.CountAsMusic(bars);
        var during = bars.Select(bar => bar.IsEmpty || bar.IsRestOnly).ToList();
        putBack();

        Assert.Equal([false, false, false], during);
        Assert.Equal(before, bars.Select(bar => (bar.IsEmpty, bar.IsRestOnly)));
    }

    [Fact]
    public void ARun_BreaksAtASectionName_ATimeChange_AndARepeat()
    {
        var withSection = Song($"\\title \"T\" . \\track \"G\" {FullBar} {EmptyBar} {EmptyBar} \\section \"Verse\" {EmptyBar} {EmptyBar} {FullBar}");
        var withTime = Song($"\\title \"T\" . \\track \"G\" {FullBar} {EmptyBar} {EmptyBar} \\ts 3 4 r.4 r.4 r.4 | r.4 r.4 r.4 | :4 5.6 6.6 7.6 |");
        var withRepeat = Song($"\\title \"T\" . \\track \"G\" {FullBar} {EmptyBar} {EmptyBar} \\ro {EmptyBar} {EmptyBar} \\rc 2 {FullBar}");

        Assert.Equal([(1, 2)], Runs(withSection)); // a bar with a section name is never part of a run
        Assert.Equal([(1, 2)], Runs(withTime)); // nor a bar with a new time signature
        Assert.Equal([(1, 2), (3, 4)], Runs(withRepeat));
    }

    // Bar 1 notes, bars 2 to 5 an empty repeated block, bar 6 notes.
    private static Score RepeatedRest(int times) =>
        Song($"\\title \"T\" . \\track \"G\" {FullBar} \\ro {EmptyBar} {EmptyBar} {EmptyBar} \\rc {times} {EmptyBar} {FullBar}");

    [Theory]
    [InlineData(2, 4)]
    [InlineData(3, 3)]
    [InlineData(4, 3)]
    public void ARestThatEndsARepeatWithACount_IsNotJoined(int times, int lastJoinedBar)
    {
        Assert.Equal([(1, lastJoinedBar)], Runs(RepeatedRest(times)));
    }

    [Fact]
    public void TheDrawnRepeatedRest_SaysHowOftenItPlays_AndTheSongStaysTheSame()
    {
        var score = RepeatedRest(4);
        var before = EditTestHelper.SavedContent(score);
        score.Stylesheet.MultiTrackMultiBarRest = true;
        score.Stylesheet.PerTrackMultiBarRest = new AlphaTab.Core.EcmaScript.Set<double>([0]);
        var apart = MultiBarRestRuns.SetApart(score, Tracks(score), 0, score.MasterBars.Count - 1);

        var texts = Stage3Drawing.Texts(score, useEditorSettings: true);
        MultiBarRestRuns.Rejoin(apart);
        score.Stylesheet.MultiTrackMultiBarRest = false;
        score.Stylesheet.PerTrackMultiBarRest = null;

        Assert.Contains("x4", texts);
        Assert.DoesNotContain("x0", texts);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void WithMultiBarRests_AnEmptyRunIsDrawnAsOneBar_TheSongStaysTheSame_AndTheCursorOpensIt()
    {
        var score = Song(FourEmptyBars);
        var before = EditTestHelper.SavedContent(score);
        var style = score.Stylesheet;

        int plain = BarsDrawn(score, null);
        int collapsed = BarsDrawn(score, () => 0);
        int opened = BarsDrawn(score, () => 2);

        Assert.Equal(score.MasterBars.Count, plain);
        Assert.Equal(score.MasterBars.Count - 3, collapsed);
        Assert.Equal(score.MasterBars.Count, opened);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.False(style.MultiTrackMultiBarRest);
        Assert.Null(style.PerTrackMultiBarRest);
        Assert.All(score.MasterBars, masterBar => Assert.False(masterBar.IsAnacrusis));
    }

    [Fact]
    public void TheScreen_DrawsTheRunOnce_OpensItWhenTheCursorGoesIn_AndClosesItWhenItLeaves()
    {
        var screen = new EditorScreen(new EditorSong(Song(FourEmptyBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetMultiBarRests(true);
        screen.Draw().Dispose();
        int closed = screen.Placed.Sum(placed => placed.Line.Bars.Count);

        Assert.Equal(screen.Score.MasterBars.Count - 3, closed);
        Assert.False(screen.IsRedrawDue);

        screen.Cursor.GoToBar(3);
        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.Equal(screen.Score.MasterBars.Count, screen.Placed.Sum(placed => placed.Line.Bars.Count));
        Assert.False(screen.IsRedrawDue);

        screen.Cursor.GoToBar(6);
        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.Equal(closed, screen.Placed.Sum(placed => placed.Line.Bars.Count));
    }

    [Fact]
    public void AClickOnTheDrawnMultiBarRest_PutsTheCursorInTheFirstBarOfTheRun()
    {
        var screen = new EditorScreen(new EditorSong(Song(FourEmptyBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetMultiBarRests(true);
        screen.Draw().Dispose();
        var (placed, bar) = screen.Placed.SelectMany(line => line.Line.Bars.Select(spot => (line, spot))).First(item => item.spot.Bar == 1);
        var staff = placed.Line.Staves.First(spot => spot.Bar.MasterBar.Index == 1);
        double x = placed.X + ((bar.Box.X + (bar.Box.Width / 2)) * screen.DrawScale);
        double y = placed.Y + ((staff.Box.Y + (staff.Box.Height / 2)) * screen.DrawScale);

        new EditorMouse(screen).Press(x, y, false, false);

        Assert.Equal(1, screen.Cursor.Bar);
    }

    [Fact]
    public void TheEditorDrawsSectionNames_NextToAMultiBarRest()
    {
        var score = Song($"\\title \"T\" . \\track \"G\" {FullBar} {EmptyBar} {EmptyBar} {EmptyBar} {FullBar} \\section \"Coda\" {EmptyBar} {EmptyBar} {EmptyBar}");
        // The page writes the names itself, above the line.
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1100, openMultiBarRestAt: () => 0);

        Assert.Contains("Coda", page.DrawWindow(0).SelectMany(line => line.Labels).Select(label => label.Text));
    }

    [Fact]
    public void ASelectionAcrossTheRun_AndTheOverlay_StillWork()
    {
        var screen = new EditorScreen(new EditorSong(Song(FourEmptyBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetMultiBarRests(true);
        screen.Draw().Dispose();

        screen.Cursor.GoToBar(0);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, screen.Score.MasterBars.Count - 1);
        var overlay = EditorOverlay.Build(screen, null, null, null, null);

        Assert.NotNull(overlay);
        Assert.Equal(screen.Score.MasterBars.Count - 3, screen.Placed.Sum(placed => placed.Line.Bars.Count));
    }

    [Fact]
    public void TheLine_IsOffByDefault_IsInTheViewMenu_AndIsOnlyAScreenSetting()
    {
        Assert.False(new EditorSettings().MultiBarRests);
        var view = EditorMenuBar.Menus.Single(menu => menu.Title == "View");
        Assert.Equal(MenuSetting.MultiBarRests, view.Items.Single(item => item.Label == "Multi-bar rests").Setting);
        var screen = new EditorScreen(new EditorSong(Song(FourEmptyBars), "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(screen.Score);

        screen.SetMultiBarRests(true);

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal("", screen.History.UndoText);
    }

    private const double BarMilliseconds = 2000;
    private const int FirstRestBar = 1;
    private const int LastRestBar = 16;

    /// <summary>Notes in bar 1, rests in bars 2 to 17 and notes after them, with the rests joined; drawn once.</summary>
    private static (EditorScreen Screen, EditorTransport Transport) PlayedRest()
    {
        var screen = new EditorScreen(new EditorSong(LongRests((1, LastRestBar), (30, 0)), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetMultiBarRests(true);
        screen.Draw().Dispose();
        return (screen, new EditorTransport(screen));
    }

    private static List<(int First, int Last, int Boxes)> Lines(EditorScreen screen) =>
        [.. screen.Placed.Select(placed => (placed.Line.FirstBar, placed.Line.LastBar, placed.Line.Bars.Count))];

    /// <summary>The shape of the play line (or bar) when the song has reached the middle of this bar.</summary>
    private static OverlayShape PlayShape(EditorScreen screen, EditorTransport transport, int bar, OverlayKind kind = OverlayKind.PlayLine)
    {
        transport.Tick((bar * BarMilliseconds) + (BarMilliseconds / 2));
        return EditorOverlay.Build(screen, null, null, transport.Highlight, null).Single(shape => shape.Kind == kind);
    }

    [Fact]
    public void WhileTheSongPlays_TheRestStaysClosed_AndThePlayLineMovesThroughItsBox()
    {
        var (screen, transport) = PlayedRest();
        var closed = Lines(screen);

        Assert.NotNull(transport.Begin().Start);
        foreach (int bar in new[] { 0, FirstRestBar, 9, LastRestBar + 1 })
        {
            Assert.True(transport.Tick((bar * BarMilliseconds) + 10));
            Assert.Equal(bar, screen.Cursor.Bar);
            Assert.False(screen.IsRedrawDue);
        }

        screen.Draw().Dispose();
        Assert.Equal(closed, Lines(screen));
        var placed = screen.Placed[0];
        var box = placed.Line.Bars.Single(spot => spot.Bar == FirstRestBar).Box;
        double left = placed.X + (box.X * screen.DrawScale);
        double right = left + (box.Width * screen.DrawScale);
        double[] places = [left, .. new[] { 2, 9, LastRestBar }.Select(bar => PlayShape(screen, transport, bar).X), right];
        Assert.Equal(places.Distinct().Order(), places);
    }

    [Fact]
    public void WhileTheSongPlays_PlayLineAsABar_ColoursTheWholeBoxOfTheRest()
    {
        var (screen, transport) = PlayedRest();
        transport.LineStyle = PlayLineStyle.Bar;
        transport.Begin();

        var inFirst = PlayShape(screen, transport, FirstRestBar, OverlayKind.PlayBar);
        var inLast = PlayShape(screen, transport, LastRestBar, OverlayKind.PlayBar);

        Assert.Equal((inFirst.X, inFirst.Width), (inLast.X, inLast.Width));
    }

    [Fact]
    public void AfterPauseInTheRest_ItIsOpenWithTheBarInView_AndPlayClosesItAgain()
    {
        var (screen, transport) = PlayedRest();
        screen.SetViewport(1100, 250, 1);
        screen.Draw().Dispose();
        transport.Begin();
        transport.Tick((9 * BarMilliseconds) + 10);

        transport.Pause();

        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.Contains(screen.Placed.SelectMany(placed => placed.Line.Bars), spot => spot.Bar == 9);
        Assert.False(screen.ShowCursor());

        transport.Begin();
        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.Equal(FirstRestBar, screen.Placed.SelectMany(placed => placed.Line.Bars).Select(spot => spot.Bar).Where(bar => bar <= LastRestBar).Max());
    }

    [Fact]
    public void WhileATakeIsWrittenIntoTheScore_TheRestOpensAsWithoutPlaying()
    {
        var (screen, transport) = PlayedRest();
        transport.Begin();
        screen.KeepsRestsClosed = false;

        transport.Tick((9 * BarMilliseconds) + 10);

        Assert.True(screen.IsRedrawDue);
        screen.Draw().Dispose();
        Assert.Contains(screen.Placed.SelectMany(placed => placed.Line.Bars), spot => spot.Bar == 9);
    }

    private static string Times(string bar, int count) => string.Concat(Enumerable.Repeat(bar + " ", count));

    // Each part is bars with notes and then empty bars; the song ends with one more bar with notes.
    private static Score LongRests(params (int Full, int Empty)[] parts) =>
        Song($"\\title \"T\" . \\track \"G\" {string.Concat(parts.Select(part => Times(FullBar, part.Full) + Times(EmptyBar, part.Empty)))}{FullBar}");

    [Fact]
    public void TheWindow_CountsAJoinedRestAsOneBar()
    {
        var score = LongRests((1, 50), (1, 20), (6, 30));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, openMultiBarRestAt: () => 0);

        Assert.Equal(score.MasterBars.Count - 1, page.DrawWindow(0)[^1].LastBar);
        Assert.Equal(score.MasterBars.Count - 1, page.ProbeLines(0)[^1].Last);
    }

    [Theory]
    [InlineData(38, 54)]
    [InlineData(39, 53)]
    [InlineData(40, 39)]
    public void TheWindow_NeverEndsInsideAJoinedRest(int barsBefore, int lastBar)
    {
        // 40 boxes: the bars with notes, the rest as one and, when there is room, the bar after it.
        var score = LongRests((barsBefore, 54 - barsBefore), (20, 0));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, openMultiBarRestAt: () => 0);

        Assert.Equal(lastBar, page.DrawWindow(0)[^1].LastBar);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(48)]
    public void TheRestUnderTheCursor_CountsWithAllItsBars_AndStaysOpenInEveryWindow(int cursorBar)
    {
        var score = LongRests((1, 50), (10, 0));
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth, openMultiBarRestAt: () => cursorBar);

        foreach (int first in new[] { 0, 10 })
        {
            var lines = page.DrawWindow(first);

            Assert.Equal(first + EditorPage.MostBarsPerStep - 1, lines[^1].LastBar);
            Assert.Equal(EditorPage.MostBarsPerStep, lines.Sum(line => line.Bars.Count));
        }
    }

    [Theory]
    [InlineData(EditorLayout.Page)]
    [InlineData(EditorLayout.HorizontalLine)]
    public void WhenTheCursorLeavesALongRest_ThePageStartsWithTheWholeRest_AndScrollsPastIt(EditorLayout layout)
    {
        var screen = new EditorScreen(new EditorSong(LongRests((3, 90), (30, 0)), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 400, 1);
        screen.SetLayout(layout);
        screen.SetMultiBarRests(true);
        screen.Cursor.GoToBar(50);
        screen.Draw().Dispose();
        screen.ScrollToBar(60);
        screen.Draw().Dispose();
        Assert.InRange(screen.FirstBar, 4, 60);

        screen.Cursor.GoToBar(0);
        screen.Draw().Dispose();
        Assert.Equal(3, screen.FirstBar);

        screen.ScrollToBar(screen.FirstBar + 1);
        screen.Draw().Dispose();
        Assert.True(screen.FirstBar > 92, $"bar {screen.FirstBar}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void WithMultiBarRestsOff_EveryBarIsDrawn_AlsoForASongSavedWithThemOn(int shownTracks)
    {
        string rest = string.Concat(Enumerable.Repeat(EmptyBar + " ", 4));
        var score = Song($"\\title \"T\" . \\track \"G\" {FullBar} {rest}{FullBar} \\track \"H\" {FullBar} {rest}{FullBar}");
        var shown = Enumerable.Range(0, shownTracks).ToList();
        var savedPerTrack = new AlphaTab.Core.EcmaScript.Set<double>([0.0]);
        score.Stylesheet.MultiTrackMultiBarRest = true;
        score.Stylesheet.PerTrackMultiBarRest = savedPerTrack;
        using var page = new EditorPage(score, shown, EditorLayout.Page, PageWidth);

        var lines = page.DrawWindow(0, score.MasterBars.Count);

        Assert.Equal(score.MasterBars.Count, lines.Sum(line => line.Bars.Count));
        Assert.True(score.Stylesheet.MultiTrackMultiBarRest);
        Assert.Same(savedPerTrack, score.Stylesheet.PerTrackMultiBarRest);
    }
}
