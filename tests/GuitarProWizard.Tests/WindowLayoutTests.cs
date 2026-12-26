using GuitarProWizard.Core.Layout;
using GuitarProWizard.Tests.Editing;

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

    // A six-string guitar with an overview of 74, a keyboard of 80 and a track strip of 56; the pane is 292 high with one row of boxes, 324 with two.
    [Theory]
    [InlineData(324, 292, false, false, true, 212, 112)]
    [InlineData(276, 324, false, false, false, 244, 88)]
    [InlineData(388, 324, false, false, true, 244, 144)]
    [InlineData(636, 292, true, true, true, 292, 270)]
    public void ALowWindow_PartsGiveWayToTheMusic(double height, double pane, bool keyboard, bool overview, bool tracks, double paneHeight, double music)
    {
        PaneRoom room = WindowLayout.FretboardRoom(height, pane, keyboardHeight: 80, overviewHeight: 74, trackStripHeight: 56, stringCount: 6);

        Assert.Equal(new PaneRoom(keyboard, overview, tracks, paneHeight), room);
        double musicHeight = height + (tracks ? 0 : 56) - (overview ? 74 : 0) - paneHeight;
        Assert.Equal(music, musicHeight);
    }

    [Theory]
    // Still too low: the pane scrolls and the music keeps 80, down to one string's row.
    [InlineData(200, 6, false, 176)]
    [InlineData(100, 6, false, 84)]
    // A track without strings keeps its keyboard, all its pane has.
    [InlineData(324, 0, true, 292)]
    [InlineData(200, 0, true, 212)]
    public void APaneThatStillDoesNotFit_Scrolls(double height, int stringCount, bool keyboard, double paneHeight)
    {
        PaneRoom room = WindowLayout.FretboardRoom(height, 292, 80, 74, 56, stringCount);

        Assert.Equal((keyboard, paneHeight), (room.ShowsKeyboard, room.PaneHeight));
    }

    [Fact]
    public void TheEditor_AsksWindowLayoutForTheFretboardPane()
    {
        string code = GuitarProWizard.Tests.Editing.AppSource.File("EditorView.xaml.cs");

        Assert.Contains("WindowLayout.FretboardRoom(", code);
        Assert.Contains("FitFretboardPane();", GuitarProWizard.Tests.Editing.AppSource.Method(code, "private void FitSplitView()"));
    }

    [Fact]
    public void TheEditor_AsksWindowLayoutForTheSplitView()
    {
        string code = GuitarProWizard.Tests.Editing.AppSource.File("EditorView.xaml.cs");

        Assert.Contains("WindowLayout.Split(", code);
        Assert.Contains("WindowLayout.SmallestRollHeight(", code);
        Assert.Contains("FitSplitView();", GuitarProWizard.Tests.Editing.AppSource.Method(code, "private void ApplyMusicView()"));
    }
    [Theory]
    [InlineData(566, true)]
    [InlineData(639, true)]
    [InlineData(640, false)]
    [InlineData(672, false)]
    [InlineData(720, false)]
    [InlineData(0, false)]
    public void AWindowUnder640High_IsLow(double height, bool expected)
    {
        Assert.Equal(expected, WindowLayout.IsLow(height));
    }

    [Fact]
    public void ALowWindow_LeavesOutTheOverviewStrip_AndMovesTheHeaderButtonsToTheRail()
    {
        string window = AppSource.File("MainWindow.xaml");

        Assert.Contains("x:Name=\"RailHelpButton\"", window);
        Assert.Contains("x:Name=\"RailSettingsButton\"", window);
        Assert.Equal(2, window.Split("ContextMenu=\"{StaticResource HelpMenu}\"").Length - 1);
        Assert.Equal(1, window.Split("Header=\"Keyboard shortcuts\"").Length - 1);
        Assert.Contains("isLowWindow && viewModel.ShowEditorArea", AppSource.File("MainWindow.xaml.cs"));
        Assert.Contains("!isLowWindow && room.ShowsOverview", AppSource.File("EditorView.xaml.cs"));
    }
}
