using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The overview strip shows the markers (a mark and a name at the bar) and the jumps as small marks, and a double-click on a bar opens the Section window.</summary>
[Collection(AlphaTabCollection.Name)]
public class SectionOverviewTests
{
    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private const double StripWidth = 400;

    private static (EditorScreen Screen, SongOverview Overview) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(FourBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var overview = new SongOverview(screen);
        overview.Rebuild();
        return (screen, overview);
    }

    [Fact]
    public void MarkersAndJumps_AreListedAsMarks_TheNamesAsLabels_AndNothingChangesWithoutThem()
    {
        var (screen, overview) = Open();
        double plainHeight = overview.Height;
        Assert.Empty(overview.BarsWith(OverviewMarks.Section));
        Assert.Empty(overview.Labels);

        Assert.True(screen.Apply(new SetSectionCommand(0, new SectionMarker("A", "Verse"))).Success);
        Assert.True(screen.Apply(new SetSectionCommand(2, new SectionMarker("", "", Segno: true))).Success);
        screen.Score.MasterBars[3].AddDirection(Direction.JumpDalSegno);
        overview.Rebuild();

        Assert.Equal([0, 2], overview.BarsWith(OverviewMarks.Section));
        Assert.Equal([3], overview.BarsWith(OverviewMarks.Jump));
        Assert.Equal([(0, "A Verse")], overview.Labels);
        Assert.Equal(plainHeight + SongOverview.LabelRowHeight, overview.Height);
    }

    [Fact]
    public void TheTip_NamesTheSectionAndTheJump()
    {
        var (screen, overview) = Open();
        Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("B", "Chorus"))).Success);
        screen.Score.MasterBars[1].AddDirection(Direction.JumpDaCapo);
        overview.Rebuild();
        double x = 1.5 * StripWidth / overview.BarCount;
        double y = overview.RowTop(0) + 1;

        Assert.Equal("G, bar 2 (section B Chorus, jump)", overview.TipAt(x, y, StripWidth));
        Assert.Equal("G, bar 1", overview.TipAt(0.5 * StripWidth / overview.BarCount, y, StripWidth));
    }

    [Fact]
    public void ADoubleClick_MovesTheCursorToTheBar_AndMapsToTheSectionWindow()
    {
        var (screen, overview) = Open();
        double x = 2.5 * StripWidth / overview.BarCount;
        double y = overview.RowTop(0) + 1;

        var action = overview.DoubleClick(x, y, StripWidth);

        Assert.Equal(EditorAction.Section, action);
        Assert.Equal(2, screen.Cursor.Bar);
        Assert.Equal("Section", EditorTools.Registry.ForAction(action!.Value)!.Label);
        Assert.Null(overview.DoubleClick(x, y, 0));
    }

    [Fact]
    public void TheTip_NamesTheSigns_AloneAndAfterTheSection()
    {
        var (screen, overview) = Open();
        Assert.True(screen.Apply(new SetSectionCommand(1, new SectionMarker("B", "Chorus", Segno: true))).Success);
        Assert.True(screen.Apply(new SetSectionCommand(3, new SectionMarker("", "", Fine: true))).Success);
        overview.Rebuild();
        double y = overview.RowTop(0) + 1;

        Assert.Equal("G, bar 2 (section B Chorus, Segno)", overview.TipAt(1.5 * StripWidth / overview.BarCount, y, StripWidth));
        Assert.Equal("G, bar 4 (Fine)", overview.TipAt(3.5 * StripWidth / overview.BarCount, y, StripWidth));
    }
}
