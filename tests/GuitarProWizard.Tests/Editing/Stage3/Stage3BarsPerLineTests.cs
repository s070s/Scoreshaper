using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-LAY-PAGE and SS-ED3-LAY-SCALE: a Guitar Pro file keeps no page size, orientation, margins, scale, spacing or first-line indent (probe rows LAY-001, LAY-002,
/// LAY-004, LAY-005, LAY-015, LAY-011), so only Bars per line (LAY-013) is built. It is the song's own choice and an untouched song prints and shows as before.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3BarsPerLineTests
{
    private const string TwelveBars = "\\title \"T\" . \\track \"G\" :1 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 | 3.6 |"; // rest-only bars would print as one multi-bar rest
    private const double PageWidth = 1200;

    private static int[] PrintedLineSizes(Score score, SheetSettings sheet)
    {
        var drawing = SheetRenderer.Draw(score, BarsPerLineChoice.Apply(score, sheet), PageWidth);
        var firstBars = drawing.Pieces.Select(piece => piece.FirstBar).Where(bar => bar >= 0).ToList();
        return [.. firstBars.Zip(firstBars.Skip(1).Append(score.MasterBars.Count), (first, next) => next - first)];
    }

    private static int[] EditorLineSizes(Score score)
    {
        using var page = new EditorPage(score, [0], EditorLayout.Page, PageWidth);
        return [.. page.DrawWindow(0).Select(line => line.LastBar - line.FirstBar + 1)];
    }

    [Fact]
    public void AnUntouchedSong_PrintsAndShowsLikeBefore_WhateverNumberTheReaderGaveIt()
    {
        var untouched = TestSongs.FromAlphaTex(TwelveBars);
        Assert.Equal(0, BarsPerLineChoice.Of(untouched));
        var sheet = new SheetSettings { FitTwoBarsPerLine = false };
        Assert.Same(sheet, BarsPerLineChoice.Apply(untouched, sheet));

        var automatic = PrintedLineSizes(TestSongs.FromAlphaTex(TwelveBars), sheet);
        Assert.Equal(automatic, PrintedLineSizes(untouched, sheet));
        Assert.Equal(EditorLineSizes(TestSongs.FromAlphaTex(TwelveBars)), EditorLineSizes(untouched));
    }

    [Fact]
    public void TheChoice_IsFollowedByThePrintAndTheEditor_AndUndoGivesTheSongItsAutoStateBack()
    {
        var sheet = new SheetSettings { FitTwoBarsPerLine = false };
        foreach (int bars in new[] { 2, 3, 4 })
        {
            var score = TestSongs.FromAlphaTex(TwelveBars);
            var command = new BarsPerLineCommand(bars);
            Assert.True(command.Apply(score).Success);

            Assert.Equal(Enumerable.Repeat(bars, 12 / bars), PrintedLineSizes(score, sheet));
            Assert.Equal(Enumerable.Repeat(bars, 12 / bars), EditorLineSizes(score));

            command.Undo(score);
            Assert.Equal(0, BarsPerLineChoice.Of(score));
            Assert.Equal(PrintedLineSizes(TestSongs.FromAlphaTex(TwelveBars), sheet), PrintedLineSizes(score, sheet));
        }
    }

    [Fact]
    public void TheChoice_IsKeptByAGuitarProSave_AndAutoTakesItAway()
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        Assert.True(new BarsPerLineCommand(5).Apply(score).Success);
        Assert.Equal(5, BarsPerLineChoice.Of(TestSongs.RoundTrip(score)));

        Assert.True(new BarsPerLineCommand(0).Apply(score).Success);
        Assert.Equal(0, BarsPerLineChoice.Of(score));
        Assert.Equal(0, BarsPerLineChoice.Of(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void ThePartPrint_FollowsTheSessionsChoiceOfThree()
    {
        var score = TestSongs.FromAlphaTex(TwelveBars);
        Assert.True(new BarsPerLineCommand(3).Apply(score).Success);
        var sheet = new SheetSettings();

        var applied = BarsPerLineChoice.Apply(score, sheet);

        Assert.Equal(3, applied.BarsPerLine);
        Assert.Equal(0, sheet.BarsPerLine);
        Assert.NotEmpty(SongParts.PrintedSheet(score, null, sheet).Bytes);
    }

    [Fact]
    public void TheWindow_OpensOnTheSongsChoice_AndASecondIdenticalChoiceIsRefused()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwelveBars), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.BarsPerLine)!;
        Assert.Equal([("bars", "Auto")], tool.StartWith!(screen));

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text));
        Assert.Equal("The bars per line are on Auto already.", tool.Run(screen, values).Message);
        Assert.True(tool.Run(screen, values.With("bars", "3")).Success); // 3 is what the reader gives a song with none: the first choice still counts
        Assert.Equal("The bars per line are set to 3 already.", tool.Run(screen, values.With("bars", "3")).Message);
        Assert.Equal("Choose Auto or a number of bars from 1 to 8.", tool.Run(screen, values.With("bars", "9")).Message);

        Assert.Equal("Undo Set bars per line", screen.History.UndoText);
        Assert.Equal("3", tool.StartWith!(screen).Single().Text);
        Assert.True(screen.Undo().Success);
        Assert.Equal("Auto", tool.StartWith!(screen).Single().Text);
    }
}
