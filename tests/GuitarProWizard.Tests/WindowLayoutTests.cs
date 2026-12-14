using GuitarProWizard.Core.Layout;

namespace GuitarProWizard.Tests;

/// <summary>The window sizes where the layout changes: 1366 wide, under 800 high, and the 900x600 minimum.</summary>
public class WindowLayoutTests
{
    [Theory]
    [InlineData(1920, LayoutMode.Wide)]
    [InlineData(1400, LayoutMode.Wide)]
    [InlineData(1366, LayoutMode.Narrow)]
    [InlineData(1280, LayoutMode.Narrow)]
    [InlineData(1100, LayoutMode.Narrow)]
    [InlineData(1099, LayoutMode.Compact)]
    [InlineData(900, LayoutMode.Compact)]
    public void ModeForWidth_FollowsTheBreakpoints(double width, LayoutMode expected)
    {
        Assert.Equal(expected, WindowLayout.ModeForWidth(width));
    }

    [Theory]
    [InlineData(540, true)]
    [InlineData(720, true)]
    [InlineData(799, true)]
    [InlineData(800, false)]
    [InlineData(1000, false)]
    [InlineData(0, false)]
    public void NowPlayingBar_HasTwoLinesOnlyWhenTheCardIsUnder800Wide(double cardWidth, bool expected)
    {
        Assert.Equal(expected, WindowLayout.NowPlayingNeedsTwoLines(cardWidth));
    }

    [Fact]
    public void NowPlayingTitleColumn_ShrinksFrom200To160WithTwoLines()
    {
        Assert.Equal(200, WindowLayout.NowPlayingTitleColumnWidth(false));
        Assert.Equal(160, WindowLayout.NowPlayingTitleColumnWidth(true));
    }

    [Fact]
    public void TheSmallestWindow_IsCompact()
    {
        Assert.Equal(LayoutMode.Compact, WindowLayout.ModeForWidth(WindowLayout.MinimumWidth));
    }

    [Theory]
    [InlineData(LayoutMode.Wide, 1080, false)]
    [InlineData(LayoutMode.Wide, 800, false)]
    [InlineData(LayoutMode.Wide, 799, true)]
    [InlineData(LayoutMode.Narrow, 768, true)]
    [InlineData(LayoutMode.Narrow, 800, false)]
    [InlineData(LayoutMode.Compact, 1080, true)]
    public void StepDescriptions_AreDroppedUnder800HighOrWhenCompact(LayoutMode mode, double height, bool expected)
    {
        Assert.Equal(expected, WindowLayout.HidesStepDescriptions(mode, height));
    }

    [Fact]
    public void StartColumn_NarrowsFrom440To400()
    {
        Assert.Equal(440, WindowLayout.StartColumnWidth(LayoutMode.Wide));
        Assert.Equal(400, WindowLayout.StartColumnWidth(LayoutMode.Narrow));
    }

    [Theory]
    [InlineData(LayoutMode.Wide, false, false)]
    [InlineData(LayoutMode.Narrow, true, true)]
    [InlineData(LayoutMode.Compact, true, true)]
    public void EditorPanels_GoBehindButtonsAsTheWindowShrinks(LayoutMode mode, bool filesBehind, bool sideBehind)
    {
        Assert.Equal(filesBehind, WindowLayout.FilesBehindButton(mode));
        Assert.Equal(sideBehind, WindowLayout.SidePanelBehindButton(mode));
    }

    [Fact]
    public void SidePanelAndStages_AreNarrowerInSmallerModes()
    {
        Assert.True(WindowLayout.SidePanelWidth(LayoutMode.Narrow) < WindowLayout.SidePanelWidth(LayoutMode.Wide));
        Assert.True(WindowLayout.StagesWidth(LayoutMode.Narrow) < WindowLayout.StagesWidth(LayoutMode.Wide));
        Assert.True(WindowLayout.StagesWidth(LayoutMode.Compact) < WindowLayout.StagesWidth(LayoutMode.Narrow));
    }
}
