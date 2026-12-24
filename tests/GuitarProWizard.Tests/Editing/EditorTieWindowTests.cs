using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Scrolling a song with tied notes: every bar window draws (SS-ED-TIE-CRASH), and drawing never changes a tie.</summary>
[Collection(AlphaTabCollection.Name)]
public class EditorTieWindowTests
{
    private const double PageWidth = 1200;
    private const int BarCount = 14;
    private const int TieCount = 24; // guitar: 13, bass: 11
    private static readonly int[] WindowSizes = [1, 2, 3, 5, 12];

    // Guitar: every bar ends tied into the next bar. Bass: a tie chain over several bars. Both tracks show tab and standard staff.
    private static string TiedSong()
    {
        var text = new StringBuilder("\\title \"Ties\" . \\track \"Guitar\" ");
        for (int bar = 0; bar < BarCount; bar++)
        {
            text.Append(bar == 0 ? ":4 3.6 5.5 2.4 3.3 | " : ":4 -.3 5.5 2.4 3.3 | ");
        }

        text.Append("\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ");
        for (int bar = 0; bar < BarCount; bar++)
        {
            text.Append(bar % 6 == 0 ? ":1 3.4 | " : ":1 -.4 | ");
        }

        return text.ToString();
    }

    private static List<string> TiesOf(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsTieDestination)
            .Select(note => $"{note.Beat.Voice.Bar.Staff.Track.Index}:{note.Beat.Voice.Bar.Index}:{note.Beat.Index}:{note.String}:{note.TieOrigin?.Beat.Voice.Bar.Index}")
            .ToList();

    [Fact]
    public async Task Drawing_WhileAReaderHoldsTheGate_DoesNotWait_ButTellsTheGate()
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        var gate = new SongReadGate();
        using var page = new EditorPage(score, [0, 1], EditorLayout.Page, PageWidth, readGate: gate);
        int tiesBefore = TiesOf(score).Count;
        using var reading = new ManualResetEventSlim();
        using var drawn = new ManualResetEventSlim();
        var reader = Task.Run(() => gate.Read(() =>
        {
            reading.Set();
            drawn.Wait(TimeSpan.FromSeconds(10));
            return 0;
        }));
        reading.Wait();

        // A window that starts at bar 5 draws the ties into it as plain notes for a moment; the reader still holds the gate, and the draw goes on.
        page.DrawWindow(5, 3);
        int touchesAfterDrawing = gate.Touches;
        drawn.Set();
        await reader;

        Assert.Equal(1, touchesAfterDrawing);
        Assert.Equal(tiesBefore, TiesOf(score).Count);
    }

    [Fact]
    public void GeneratedSong_HasTiesAcrossBarLines()
    {
        var ties = TiesOf(TestSongs.FromAlphaTex(TiedSong()));

        Assert.Equal(TieCount, ties.Count);
    }

    [Theory]
    [InlineData(EditorLayout.Page)]
    [InlineData(EditorLayout.HorizontalLine)]
    public void EveryWindowStart_DrawsTiedBars(EditorLayout layout)
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        var failures = new List<string>();
        using var page = new EditorPage(score, [0, 1], layout, PageWidth);

        foreach (int size in WindowSizes)
        {
            for (int first = 0; first < BarCount; first++)
            {
                try
                {
                    var lines = page.DrawWindow(first, size);
                    Assert.Equal(first, lines[0].FirstBar);
                }
                catch (InvalidDataException problem)
                {
                    failures.Add($"start {first}, {size} bars: {problem.Message}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void WindowsAcrossASystemBreak_DrawWithEachTrackAlone()
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        foreach (var track in new[] { 0, 1 })
        {
            using var narrow = new EditorPage(score, [track], EditorLayout.Page, 500);
            for (int first = 0; first < BarCount; first++)
            {
                Assert.NotEmpty(narrow.DrawWindow(first, 6));
            }
        }
    }

    [Fact]
    public void ScrollingTheScreenBarByBar_NeverThrowsAndKeepsEveryTie()
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        var tiesBefore = TiesOf(score);
        byte[] before = TestSongs.ToGuitarProBytes(score);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(900, 500, 1);

        for (int bar = 0; bar < BarCount; bar++)
        {
            screen.ScrollToBar(bar);
            using var bitmap = screen.Draw();
        }

        Assert.Equal(tiesBefore, TiesOf(score));
        Assert.Equal(tiesBefore, TiesOf(TestSongs.RoundTrip(score)));
        Assert.Equal(before.Length, TestSongs.ToGuitarProBytes(score).Length);
    }

    [Fact]
    public void RedrawingTheChangedLine_KeepsWorkingWhenTheLineStartsInATie()
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        using var page = new EditorPage(score, [0, 1], EditorLayout.Page, PageWidth);
        var lines = page.DrawWindow(0, 12);

        foreach (var line in lines.ToList())
        {
            var redrawn = page.RedrawChangedLine(line.FirstBar);
            Assert.Equal(line.FirstBar, redrawn.FirstBar);
        }

        Assert.Equal(TieCount, TiesOf(score).Count);
    }

    // A tie whose first note is on a track that is not shown cannot be drawn by alphaTab, whatever the window: the song itself is wrong.
    private static Score SongWithATieAlphaTabCannotDraw()
    {
        var score = TestSongs.FromAlphaTex(TiedSong());
        var note = score.Tracks[0].Staves[0].Bars[5].Voices[0].Beats[1].Notes[0];
        note.IsTieDestination = true;
        note.TieOrigin = score.Tracks[1].Staves[0].Bars[4].Voices[0].Beats[0].Notes[0];
        return score;
    }

    [Fact]
    public void WindowThatCannotBeDrawn_ShowsNothingAndLogsOncePerSong()
    {
        using var logs = new TempFolder("tie-logs");
        string oldFolder = CrashLog.Folder;
        CrashLog.Folder = logs.Path;
        try
        {
            var score = SongWithATieAlphaTabCannotDraw();
            using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
            screen.SetViewport(900, 500, 1);
            screen.SetTracks([0]);

            // Windows from bar 0 to 4 hold the bad tie; later ones start behind it or leave it out.
            for (int bar = 0; bar < 5; bar++)
            {
                screen.ScrollToBar(bar);
                using var bitmap = screen.Draw();
                Assert.Empty(screen.Placed);
                Assert.NotEqual("", screen.DrawProblem);
            }

            Assert.Single(Directory.GetFiles(logs.Path));
            screen.ScrollToBar(12);
            using var drawn = screen.Draw();
            Assert.Equal("", screen.DrawProblem);
            Assert.NotEmpty(screen.Placed);
        }
        finally
        {
            CrashLog.Folder = oldFolder;
        }
    }

    private const int LinkedBarCount = 8;

    // A hammer-on, a pull-off and a legato slide go over a bar line; a legato slur and a slur are added as the MusicXML reader sets them.
    private static Score SongWithLinksOverBarLines()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"L\" . :4 r r r 5.3{h} | 7.3 r r 9.4{h} | 7.4 r r 5.5{sl} | 9.5 r r 8.6 | 7.6 r r 3.3 | 5.3 r r 3.2 | 5.2 r r r | r r r r |");
        var bars = score.Tracks[0].Staves[0].Bars;
        bars[3].Voices[0].Beats[3].IsLegatoOrigin = true;
        bars[4].Voices[0].Beats[0].IsLegatoOrigin = true;
        var start = bars[5].Voices[0].Beats[3].Notes[0];
        var end = bars[6].Voices[0].Beats[0].Notes[0];
        start.SlurDestination = end;
        end.SlurOrigin = start;
        end.IsSlurDestination = true;
        return score;
    }

    private static List<string> LinksOf(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes.Select(note =>
                $"{beat.Voice.Bar.Index}:{beat.Index} {beat.IsLegatoOrigin} {beat.EffectSlurOrigin?.Id} {note.EffectSlurOrigin?.Id} {note.IsSlurDestination} {note.IsTieDestination}"))
            .ToList();

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void EveryWindowStart_DrawsLinksOverBarLines_AndPutsThemBack(bool showTab, bool showStandard)
    {
        var score = SongWithLinksOverBarLines();
        var staff = score.Tracks[0].Staves[0];
        staff.ShowTablature = showTab;
        staff.ShowStandardNotation = showStandard;
        var links = LinksOf(score);
        var saved = EditTestHelper.SavedContent(score);
        var failures = new List<string>();
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);

        foreach (int size in new[] { 1, 3, 12 })
        {
            for (int first = 0; first < LinkedBarCount; first++)
            {
                try
                {
                    foreach (var line in page.DrawWindow(first, size).ToList())
                    {
                        page.RedrawChangedLine(line.FirstBar);
                    }
                }
                catch (InvalidDataException problem)
                {
                    failures.Add($"start {first}, {size} bars: {problem.Message}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal(links, LinksOf(score));
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }
}
