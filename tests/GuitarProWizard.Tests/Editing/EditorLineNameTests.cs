using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A line drawn from the middle of the song (the changed line drawn alone, or a window after a jump) has no track name, so its bars keep their place and width (R15-VS07-001).</summary>
public class EditorLineNameTests
{
    private const int FourPerLine = 4;
    private const int ThirdLineStart = 2 * FourPerLine;

    // Names on the first line only. With a held note, line 3 begins with a note tied from line 2 (which a drawing from there on cannot show).
    private static EditorScreen Open(bool startsWithAHeldNote = false)
    {
        var bars = Enumerable.Range(0, 24).Select(bar => startsWithAHeldNote && bar == ThirdLineStart ? ":4 -.6 3.4 3.5 5.6" : ":4 3.3 3.4 3.5 5.6");
        var score = TestSongs.FromAlphaTex("\\title \"Names\" . \\track \"Guitar\" " + string.Join(" | ", bars));
        score.Stylesheet.SingleTrackTrackNamePolicy = TrackNamePolicy.FirstSystem;
        score.Stylesheet.MultiTrackTrackNamePolicy = TrackNamePolicy.FirstSystem;
        Assert.True(new BarsPerLineCommand(FourPerLine).Apply(score).Success);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 2000, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static void EditLine3(EditorScreen screen)
    {
        Assert.True(screen.Apply(new TestEditCommand(0, ThirdLineStart + 1, 1, beat => beat.Notes[0].Fret = 5, "Set fret")).Success);
        screen.Draw().Dispose();
    }

    private static List<double> BarEdges(EditorLine line) => line.Bars.SelectMany(bar => new[] { bar.Box.X, bar.Box.X + bar.Box.Width }).ToList();

    private static byte[] Pixels(EditorLine line)
    {
        using var bitmap = EditorTestParts.Bitmap(line, 1);
        return bitmap.Bytes;
    }

    private static void AssertSameEdges(EditorLine expected, EditorLine actual) =>
        Assert.All(BarEdges(expected).Zip(BarEdges(actual)), pair => Assert.Equal(pair.First, pair.Second, 0.5));

    [Fact]
    public void TheLineDrawnAloneAfterAnEdit_KeepsThePlaceAndWidthOfItsBars()
    {
        using var screen = Open();
        var before = screen.Placed[2].Line;

        EditLine3(screen);

        Assert.NotSame(before.Picture, screen.Placed[2].Line.Picture);
        AssertSameEdges(before, screen.Placed[2].Line);
    }

    [Fact]
    public void AfterSettle_TheEditedLineLooksAsOnAScreenOpenedOnTheSong_WithItsTie()
    {
        using var screen = Open(startsWithAHeldNote: true);
        EditLine3(screen);

        screen.Settle();
        screen.Draw().Dispose();

        using var fresh = new EditorScreen(new EditorSong(screen.Score, "", SongPlace.New, [], []));
        fresh.SetViewport(1100, 2000, 1);
        fresh.Draw().Dispose();
        Assert.True(Pixels(fresh.Placed[2].Line).SequenceEqual(Pixels(screen.Placed[2].Line)));
    }

    [Fact]
    public void AWindowFromTheMiddleOfTheSong_WritesNoNameAtItsFirstLine()
    {
        using var screen = Open();
        var inTheSong = screen.Placed[2].Line;
        // The name takes room on the first line of the song.
        Assert.True(screen.Placed[0].Line.Bars[0].Box.X > screen.Placed[1].Line.Bars[0].Box.X);

        // A second screen jumps there, so it has no picture kept from the window that starts at bar 1.
        using var jumped = new EditorScreen(new EditorSong(screen.Score, "", SongPlace.New, [], []));
        jumped.SetViewport(1100, 2000, 1);
        jumped.ScrollToBar(ThirdLineStart);
        jumped.Draw().Dispose();

        AssertSameEdges(inTheSong, jumped.Placed[0].Line);
    }

    [Fact]
    public void DrawingFromTheMiddle_LeavesTheSongsNameRulesAsTheyWere()
    {
        using var screen = Open();
        var before = StaffNameStyle.Of(screen.Score);

        screen.ScrollToBar(ThirdLineStart);
        screen.Draw().Dispose();

        Assert.Equal(before, StaffNameStyle.Of(screen.Score));
    }
}
