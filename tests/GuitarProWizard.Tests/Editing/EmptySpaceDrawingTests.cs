using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing.Stage3;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Empty space in a bar: alphaTab draws nothing there, the rule finds the bar, and its bar number is red for the drawing only.</summary>
[Collection(AlphaTabCollection.Name)]
public class EmptySpaceDrawingTests
{
    private const string TwoBars = "\\tempo 120 . :4 7.6 r 7.6 7.6 | 9.6 9.6 9.6 9.6 |";

    private static Score OpenWithNumbers()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.Stylesheet.BarNumberDisplay = BarNumberDisplay.AllBars;
        return score;
    }

    private static Bar BarOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar];

    private static void LeaveSpaceAtTheRest(Score score)
    {
        var rest = new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null);
        Assert.True(new DeleteSelectionCommand([rest]).Apply(score).Success);
    }

    private static int RestSigns(Score score) => Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.RestQuarter);

    private static bool IsRed(Color colour) => colour.R > 150 && colour.G < 100 && colour.B < 100;

    private static List<bool> NumberIsRed(Score score) =>
        [.. Stage3Drawing.TextColours(score, useEditorSettings: true).Where(item => item.Text.Trim() is "1" or "2").Select(item => IsRed(item.Colour))];

    [Fact]
    public void AlphaTab_DrawsAnEmptyBeatAsNothing_NoRestSign()
    {
        var score = OpenWithNumbers();
        Assert.Equal(1, RestSigns(score));

        LeaveSpaceAtTheRest(score);

        Assert.True(BarOf(score, 0).Voices[0].Beats[1].IsEmpty);
        Assert.Equal(0, RestSigns(score));
    }

    [Fact]
    public void HasEmptySpace_IsTrueOnlyForABarWithAnEmptyBeatNextToOtherBeats()
    {
        var score = OpenWithNumbers();
        Assert.False(BarRules.HasEmptySpace(BarOf(score, 0)));

        LeaveSpaceAtTheRest(score);

        Assert.True(BarRules.HasEmptySpace(BarOf(score, 0)));
        Assert.False(BarRules.HasEmptySpace(BarOf(score, 1)));
    }

    [Fact]
    public void ABarWithEmptySpace_ShowsItsNumberInRed_AFullBarKeepsItsColour_AndTheSongKeepsNoStyle()
    {
        var score = OpenWithNumbers();
        LeaveSpaceAtTheRest(score);
        Assert.Equal([false, false], NumberIsRed(score));

        var painted = EmptySpaceBarNumbers.Show(score.Tracks[0].Staves.SelectMany(staff => staff.Bars));

        Assert.Equal([true, false], NumberIsRed(score));
        EmptySpaceBarNumbers.Restore(painted);
        Assert.Equal([false, false], NumberIsRed(score));
        Assert.Null(BarOf(score, 0).Style);
    }

    [Fact]
    public void TheEditorPage_DrawsTheBars_AndLeavesNoBarStyleBehind()
    {
        var score = OpenWithNumbers();
        LeaveSpaceAtTheRest(score);
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);

        Assert.NotEmpty(page.DrawWindow(0));

        Assert.Null(BarOf(score, 0).Style);
    }
}
