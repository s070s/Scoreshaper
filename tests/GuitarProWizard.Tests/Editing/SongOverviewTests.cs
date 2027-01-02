using System.Diagnostics;
using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Budgets;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class SongOverviewTests(ITestOutputHelper output)
{
    // Two tracks, five bars. Track A has notes in bars 1, 3 and 5 (1-based), track B in bars 3 and 5. Bar 2 has a new tempo,
    // bar 3 a new key, bar 4 a new time signature (3/4, which bar 5 keeps).
    private const string TwoTracks =
        "\\title \"Overview\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | \\tempo 140 r r r r | \\ks D 2.6 2.6 2.6 2.6 | \\ts 3 4 :4 r r r | 3.6 3.6 3.6 | " +
        "\\track \"B\" :4 r r r r | r r r r | 5.5 5.5 5.5 5.5 | r r r | 1.5 1.5 1.5 |";

    private const double StripWidth = 500;

    private static (EditorScreen Screen, SongOverview Overview) Open(string song)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var overview = new SongOverview(screen);
        overview.Rebuild();
        return (screen, overview);
    }

    /// <summary>The point in the middle of a cell of a strip <see cref="StripWidth"/> wide.</summary>
    private static (double X, double Y) Centre(SongOverview overview, int track, int bar) =>
        ((bar + 0.5) * StripWidth / overview.BarCount, overview.RowTop(track) + (overview.RowHeight / 2));

    [Fact]
    public void Move_StepsTheCursorByBarAndTrack_StaysInTheSong_AndEndsTheSelection()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 2);

        Assert.True(overview.Move(OverviewMove.NextBar));
        Assert.Equal((0, 1), (overview.CursorTrack, overview.CursorBar));
        Assert.True(screen.Selection.IsEmpty);
        overview.Move(OverviewMove.PreviousBar);
        overview.Move(OverviewMove.PreviousBar);
        Assert.Equal(0, overview.CursorBar);
        overview.Move(OverviewMove.LastBar);
        overview.Move(OverviewMove.NextBar);
        Assert.Equal(4, overview.CursorBar);
        overview.Move(OverviewMove.TrackBelow);
        overview.Move(OverviewMove.TrackBelow);
        Assert.Equal((1, 4), (overview.CursorTrack, overview.CursorBar));
        overview.Move(OverviewMove.TrackAbove);
        overview.Move(OverviewMove.FirstBar);
        Assert.Equal((0, 0), (overview.CursorTrack, overview.CursorBar));
    }

    [Fact]
    public void Rebuild_HasOneRowPerTrackAndOneCellPerBar_FilledWhereTheBarHasNotes()
    {
        var (_, overview) = Open(TwoTracks);

        Assert.Equal((2, 5), (overview.TrackCount, overview.BarCount));
        Assert.Equal([true, false, true, false, true], Enumerable.Range(0, 5).Select(bar => overview.IsFilled(0, bar)));
        Assert.Equal([false, false, true, false, true], Enumerable.Range(0, 5).Select(bar => overview.IsFilled(1, bar)));
        Assert.Equal([new BarRun(0, 0), new BarRun(2, 2), new BarRun(4, 4)], overview.FilledRuns(0));
        Assert.Equal([new BarRun(2, 2), new BarRun(4, 4)], overview.FilledRuns(1));
    }

    [Fact]
    public void Marks_ShowWhereTheTempoTheKeyAndTheTimeSignatureChange()
    {
        var (_, overview) = Open(TwoTracks);

        Assert.Equal([OverviewMarks.None, OverviewMarks.Tempo, OverviewMarks.Key, OverviewMarks.Time, OverviewMarks.None], Enumerable.Range(0, 5).Select(overview.MarksAt));
        Assert.Equal([2], overview.BarsWith(OverviewMarks.Key));
    }

    [Fact]
    public void Rebuild_ShowsAnEditAtOnce()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Cursor.GoToBar(1);
        Assert.True(screen.Entry.TypeFret(3).Success);

        overview.Rebuild();

        Assert.True(overview.IsFilled(0, 1));
    }

    [Fact]
    public void RebuildIfSongChanged_ReadsTheSongOnlyAfterAnEditAnUndoOrARedo_AndThenIsTheSameAsARebuild()
    {
        var (screen, overview) = Open(TwoTracks);
        overview.RebuildIfSongChanged();
        Assert.False(overview.IsFilled(0, 1));

        screen.Cursor.GoToBar(1);
        Assert.True(screen.Entry.TypeFret(3).Success);
        overview.RebuildIfSongChanged();
        Assert.True(overview.IsFilled(0, 1));

        screen.Undo();
        overview.RebuildIfSongChanged();
        Assert.False(overview.IsFilled(0, 1));

        screen.Redo();
        overview.RebuildIfSongChanged();
        var incremental = Enumerable.Range(0, 2).SelectMany(track => Enumerable.Range(0, 5).Select(bar => overview.IsFilled(track, bar))).ToList();
        overview.Rebuild();
        Assert.Equal(Enumerable.Range(0, 2).SelectMany(track => Enumerable.Range(0, 5).Select(bar => overview.IsFilled(track, bar))), incremental);
        Assert.True(overview.IsFilled(0, 1));
    }

    [Fact]
    public void CellAt_FindsTheTrackRowAndTheBarColumn_AndClampsOutsidePoints()
    {
        var (_, overview) = Open(TwoTracks);
        var (x, y) = Centre(overview, 1, 3);

        Assert.Equal(new OverviewCell(1, 3), overview.CellAt(x, y, StripWidth));
        Assert.Equal(new OverviewCell(0, 0), overview.CellAt(10, 2, StripWidth));
        Assert.Equal(new OverviewCell(1, 4), overview.CellAt(StripWidth + 50, overview.Height + 50, StripWidth));
        Assert.Equal(new OverviewCell(0, 0), overview.CellAt(-5, -5, StripWidth));
    }

    // A point in the band above the rows, which holds the marks and section names.
    private const double InBand = 2;

    [Fact]
    public void APressOrADoubleClickInTheBand_GoesToTheBar_AndKeepsTheTrack()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Cursor.GoToBar(0, 1);
        var (x, _) = Centre(overview, 0, 3);

        Assert.True(overview.Press(x, InBand, StripWidth));
        Assert.Equal((1, 3), (overview.CursorTrack, overview.CursorBar));
        overview.Release();
        screen.Cursor.GoToBar(0, 1);
        Assert.Equal(EditorAction.Section, overview.DoubleClick(x, InBand, StripWidth));
        Assert.Equal((1, 3), (overview.CursorTrack, overview.CursorBar));
    }

    [Fact]
    public void TheBand_HasTheMenuOfTheCursorsTrack_AndATipWithoutATrackName()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Cursor.GoToBar(0, 1);
        var (x, _) = Centre(overview, 0, 2);

        Assert.Equal(new OverviewCell(1, 2), overview.ClickCellAt(x, InBand, StripWidth));
        Assert.Equal("Bar 3 (key change)", overview.TipAt(x, InBand, StripWidth));
    }

    [Fact]
    public void ADragAlongTheBand_SelectsTheActiveTrackAlone()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Cursor.GoToBar(0, 1);

        overview.Press(Centre(overview, 0, 0).X, InBand, StripWidth);
        overview.Drag(Centre(overview, 0, 2).X, InBand, StripWidth);

        Assert.Empty(overview.SelectedRuns(0));
        Assert.Equal([new BarRun(0, 2)], overview.SelectedRuns(1));
    }

    [Fact]
    public void ADragFromARowToAboveTheStrip_StillReachesTheFirstTrack()
    {
        var (_, overview) = Open(TwoTracks);
        var (x, y) = Centre(overview, 1, 2);

        overview.Press(x, y, StripWidth);
        overview.Drag(Centre(overview, 1, 0).X, -5, StripWidth);

        Assert.Equal([new BarRun(0, 2)], overview.SelectedRuns(0));
        Assert.Equal([new BarRun(0, 2)], overview.SelectedRuns(1));
    }

    [Fact]
    public void Tip_NamesTheTrackTheBarAndItsChanges()
    {
        var (_, overview) = Open(TwoTracks);
        var (x, y) = Centre(overview, 1, 2);

        Assert.Equal("B, bar 3 (key change)", overview.TipAt(x, y, StripWidth));
        Assert.Equal("A, bar 1", overview.TipAt(1, overview.RowTop(0) + 1, StripWidth));
    }

    [Fact]
    public void Press_PutsTheCursorAtTheBarInThatTrack_AndEndsTheSelection()
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Selection.SelectSong(screen.Score);
        var (x, y) = Centre(overview, 1, 2);

        Assert.True(overview.Press(x, y, StripWidth));

        Assert.Equal((1, 2, 0), (screen.Cursor.Track, screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal((1, 2), (overview.CursorTrack, overview.CursorBar));
    }

    [Fact]
    public void Drag_SelectsTheBarsFromThePressToHereAcrossTheTracks_InEitherDirection()
    {
        var (screen, overview) = Open(TwoTracks);
        var (startX, startY) = Centre(overview, 0, 1);
        var (endX, endY) = Centre(overview, 1, 2);
        overview.Press(startX, startY, StripWidth);

        overview.Drag(endX, endY, StripWidth);

        var bars = screen.Selection.Items.Select(item => (item.Position.Track, item.Position.Bar)).Distinct().Order().ToList();
        Assert.Equal([(0, 1), (0, 2), (1, 1), (1, 2)], bars);
        Assert.Equal([new BarRun(1, 2)], overview.SelectedRuns(1));
        Assert.Equal(4, overview.SelectedCells);
        Assert.Equal(1, screen.Cursor.Bar);

        overview.Drag(startX, startY, StripWidth);
        Assert.True(screen.Selection.IsEmpty);
        overview.Drag(endX / 5, endY, StripWidth);
        Assert.Equal([new BarRun(0, 1)], overview.SelectedRuns(0));
    }

    [Theory]
    [InlineData(SelectionMode.New)]
    [InlineData(SelectionMode.Add)]
    public void Cancel_BringsBackTheChoiceFromBeforeThePress(SelectionMode mode)
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Selection.SelectBars(screen.Score, 0, 0, 3, 3);
        var before = screen.Selection.Items.ToList();
        var anchorBefore = screen.Selection.Anchor;
        screen.Selection.Mode = mode;
        var (startX, startY) = Centre(overview, 0, 1);
        var (endX, endY) = Centre(overview, 1, 2);
        overview.Press(startX, startY, StripWidth);
        overview.Drag(endX, endY, StripWidth);

        Assert.True(overview.Cancel());

        Assert.Equal(before, screen.Selection.Items);
        Assert.Equal(anchorBefore, screen.Selection.Anchor);
        Assert.Equal([new BarRun(3, 3)], overview.SelectedRuns(0));
        Assert.Equal(1, screen.Cursor.Bar);
        overview.Drag(endX, endY, StripWidth);
        Assert.Equal(before, screen.Selection.Items);
        Assert.False(overview.Cancel());
    }

    [Fact]
    public void Drag_WithoutAPress_DoesNothing()
    {
        var (screen, overview) = Open(TwoTracks);
        var (x, y) = Centre(overview, 1, 3);
        overview.Press(x, y, StripWidth);
        overview.Release();

        overview.Drag(5, 5, StripWidth);

        Assert.True(screen.Selection.IsEmpty);
    }

    [Fact]
    public void RightClickOnATrackRow_GivesThatTracksMenu()
    {
        var (screen, overview) = Open(TwoTracks);
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        var cell = overview.CellAt(Centre(overview, 1, 3).X, Centre(overview, 1, 3).Y, StripWidth)!.Value;

        var target = menu.Select(null, cell.Track);

        Assert.Equal(MenuTarget.Track, target);
        Assert.Equal(1, screen.Cursor.Track);
        Assert.Contains(menu.Items(MenuTarget.Track), item => item.Label == "Tuning…");
    }

    private const int LongSongTracks = 12;
    private const int LongSongBars = 400;

    private static string LongSong()
    {
        var text = new StringBuilder("\\title \"Long\" . ");
        for (int track = 0; track < LongSongTracks; track++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\\track \"T{track}\" :4 ");
            text.Append(string.Join(" | ", Enumerable.Range(0, LongSongBars).Select(bar => (bar + track) % 3 == 0 ? "r r r r" : "0.6 2.6 3.6 0.6")));
            text.Append(" | ");
        }

        return text.ToString();
    }

    [BudgetFact]
    [Trait("Category", "Budget")]
    public void LongSong_WithManyTracks_IsRebuiltInUnderTwoSeconds()
    {
        var (_, overview) = Open(LongSong());
        var timer = Stopwatch.StartNew();

        overview.Rebuild();

        long rebuildMilliseconds = timer.ElapsedMilliseconds;
        output.WriteLine($"Rebuild of {LongSongTracks} tracks x {LongSongBars} bars: {rebuildMilliseconds} ms");
        Assert.True(rebuildMilliseconds < 2000, $"Rebuild took {rebuildMilliseconds} ms");
    }

    [Fact]
    public void LongSong_WithManyTracks_IsBuiltAndHit()
    {
        const int Tracks = LongSongTracks;
        const int Bars = LongSongBars;
        var (screen, overview) = Open(LongSong());
        overview.Rebuild();

        Assert.Equal((Tracks, Bars), (overview.TrackCount, overview.BarCount));
        Assert.True(overview.IsFilled(0, 1));
        Assert.False(overview.IsFilled(0, 0));
        Assert.True(overview.Height <= 140);
        Assert.Equal(new OverviewCell(Tracks - 1, Bars - 1), overview.CellAt(StripWidth, overview.Height, StripWidth));
        Assert.Equal(Bars, screen.Score.MasterBars.Count);
    }

    [Theory]
    [InlineData(SelectionMode.New, "4,5")]
    [InlineData(SelectionMode.Add, "1,2,4,5")]
    [InlineData(SelectionMode.Subtract, "1,2")]
    public void ADragOnTheStrip_JoinsTheSelectionAsTheSwitchSays(SelectionMode mode, string expected)
    {
        var (screen, overview) = Open(TwoTracks);
        var (startX, startY) = Centre(overview, 0, mode == SelectionMode.Subtract ? 2 : 3);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, mode == SelectionMode.Subtract ? 3 : 1);
        screen.Selection.Mode = mode;

        overview.Press(startX, startY, StripWidth);
        overview.Drag(Centre(overview, 0, 4).X, startY, StripWidth);

        var bars = screen.Selection.Items.Select(item => item.Position.Bar + 1).Distinct().Order();
        Assert.Equal(expected, string.Join(",", bars));
    }

    [Theory]
    [InlineData(SelectionMode.Add)]
    [InlineData(SelectionMode.Subtract)]
    public void APlainClickOnTheStrip_KeepsTheSelection_WithAddOrSubtract(SelectionMode mode)
    {
        var (screen, overview) = Open(TwoTracks);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        screen.Selection.Mode = mode;
        var (x, y) = Centre(overview, 1, 2);

        overview.Press(x, y, StripWidth);
        overview.Release();

        Assert.Equal(4, screen.Selection.Items.Count);
        Assert.Equal((1, 2), (screen.Cursor.Track, screen.Cursor.Bar));
    }
    // ----- SS-QB9-C09-C01 and SS-QB10-C09-C02 -----

    [Theory]
    [InlineData(0.5, 60, 0.75, 120, true)]
    [InlineData(0.5, 120, 0.75, 120, false)]
    [InlineData(0, 60, 0, 120, false)]
    public void Marks_TellOfATempoThatChangesInsideTheBar_EvenWhenItComesBack(double firstPlace, double firstTempo, double secondPlace, double secondTempo, bool isMarked)
    {
        var (screen, overview) = Open("\\tempo 120 . :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |");
        var marks = screen.Score.MasterBars[1].TempoAutomations;
        marks.Add(new Automation { Type = AutomationType.Tempo, Value = firstTempo, RatioPosition = firstPlace });
        marks.Add(new Automation { Type = AutomationType.Tempo, Value = secondTempo, RatioPosition = secondPlace });

        overview.Rebuild();

        Assert.Equal(isMarked, overview.MarksAt(1).HasFlag(OverviewMarks.Tempo));
        Assert.False(overview.MarksAt(2).HasFlag(OverviewMarks.Tempo));
    }

    private const string NotesThenThreeRestBars = "\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | r r r r | r r r r | r r r r |";

    [Fact]
    public void Rebuild_FillsABarThatRepeatsTheBarBefore_AsItPlaysNotes()
    {
        var (screen, overview) = Open(NotesThenThreeRestBars);
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        bars[1].SimileMark = SimileMark.Simple;
        bars[2].SimileMark = SimileMark.Simple;

        overview.Rebuild();

        Assert.Equal([true, true, true, false], Enumerable.Range(0, 4).Select(bar => overview.IsFilled(0, bar)));
    }

    [Fact]
    public void Rebuild_FillsBothBarsOfTheSignForTwoBars()
    {
        var (screen, overview) = Open("\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | 1.6 1.6 1.6 1.6 | r r r r | r r r r |");
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        bars[2].SimileMark = SimileMark.FirstOfDouble;
        bars[3].SimileMark = SimileMark.SecondOfDouble;

        overview.Rebuild();

        Assert.Equal([true, true, true, true], Enumerable.Range(0, 4).Select(bar => overview.IsFilled(0, bar)));
    }

    [Fact]
    public void Rebuild_LeavesASignAfterAnEmptyBarEmpty()
    {
        var (screen, overview) = Open("\\title \"T\" . \\track \"A\" :4 r r r r | r r r r |");
        screen.Score.Tracks[0].Staves[0].Bars[1].SimileMark = SimileMark.Simple;

        overview.Rebuild();

        Assert.False(overview.IsFilled(0, 1));
    }
}
