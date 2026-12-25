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

    [Fact]
    public void TheSmallestMusicHeight_Is80()
    {
        Assert.Equal(80, WindowLayout.SmallestMusicHeight);
    }

    [Fact]
    public void TheSmallestRoll_HoldsItsBars_TheRuler_AndFourRowsOfNotes()
    {
        // A tool bar on two lines, the scroll bar and the status line, 105 units; the ruler 52; four rows of 14.
        Assert.Equal(213, WindowLayout.SmallestRollHeight(105));
    }

    [Theory]
    // Room for both: the share rules, and nothing gives way.
    [InlineData(600, 0.5, true, true, 300, 300)]
    // The share would leave the roll or the score too little.
    [InlineData(305, 0.5, true, true, 92, 213)]
    [InlineData(600, 0.95, true, true, 80, 520)]
    // Too little: the overview strip goes first, then the track strip, and only then the score shrinks.
    [InlineData(260, 0.5, false, true, 87, 213)]
    [InlineData(220, 0.5, false, false, 87, 213)]
    [InlineData(150, 0.5, false, false, 17, 213)]
    [InlineData(80, 0.5, false, false, 0, 160)]
    public void TheSplitView_KeepsRowsOfNotes(double height, double share, bool overview, bool tracks, double score, double roll)
    {
        SplitRoom room = WindowLayout.Split(height, share, 213, overviewHeight: 40, trackStripHeight: 40);

        Assert.Equal(new SplitRoom(overview, tracks, score, roll), room);
    }

    [Fact]
    public void TheEditor_AsksWindowLayoutForTheSplitView()
    {
        string code = GuitarProWizard.Tests.Editing.AppSource.File("EditorView.xaml.cs");

        Assert.Contains("WindowLayout.Split(", code);
        Assert.Contains("WindowLayout.SmallestRollHeight(", code);
        Assert.Contains("FitSplitView();", GuitarProWizard.Tests.Editing.AppSource.Method(code, "private void ApplyMusicView()"));
    }
}
