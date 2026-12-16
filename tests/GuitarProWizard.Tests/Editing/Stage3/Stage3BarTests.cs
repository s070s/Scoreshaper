using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>SS-ED3 bar lines and bar numbers: inserting before a pickup bar, the double barline, the bar number display.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3BarTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Open() => TestSongs.FromAlphaTex(Song);

    [Fact]
    public void InsertingBeforeAPickupBar_IsRefusedWithAPlainSentence_AndTheSongStaysSaveable()
    {
        var score = Open();
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);

        var result = new InsertBarsCommand(0, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The first bar is a pickup bar, so no bar can go before it: take the pickup off first, or insert after it.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
        Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
    }

    /// <summary>The line drawn at the end of every bar but the last, as alphaTab resolves it, for example "Regular LightLight".</summary>
    private static string EndLines(Score score) =>
        string.Join(" ", score.Tracks[0].Staves[0].Bars.Take(score.MasterBars.Count - 1).Select(bar => bar.GetActualBarLineRight().ToString()));

    [Fact]
    public void ADoubleBarline_IsKeptByASave_IsDrawnAsOne_AndIsUndoneByUndo()
    {
        string applied = Stage2.Stage2MarkHelper.AssertKeptByASaveAndUndoneByUndo(Open(), new SetBarlineCommand(0, true), EndLines);

        Assert.Equal("LightLight Regular", applied);
    }

    [Fact]
    public void ANormalBarline_TakesTheDoubleOneAway_ForEveryTrack_AndUndoRedoWork()
    {
        using var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song + " \\track \"B\" :4 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(new SetBarlineCommand(1, true)).Success);
        Assert.Equal("Regular LightLight", EndLines(screen.Score));
        Assert.Equal("Undo Set double barline", screen.History.UndoText);

        Assert.True(screen.Apply(new SetBarlineCommand(1, false)).Success);

        Assert.Equal("Regular Regular", EndLines(screen.Score));
        Assert.Equal("Undo Set normal barline", screen.History.UndoText);
        Assert.True(screen.Undo().Success);
        Assert.Equal("Regular LightLight", EndLines(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal("Regular Regular", EndLines(screen.Score));
    }

    [Fact]
    public void ARefusedBarline_SaysWhy_AndChangesNothing()
    {
        var score = Open();

        Assert.Equal("The last bar ends with the final barline already.", new SetBarlineCommand(2, true).Apply(score).Message);
        Assert.Equal("The song has bars 1 to 3.", new SetBarlineCommand(3, true).Apply(score).Message);
        Assert.Equal("Bar 1 ends with a normal barline already.", new SetBarlineCommand(0, false).Apply(score).Message);
        Assert.True(new SetBarlineCommand(0, true).Apply(score).Success);
        Assert.Equal("Bar 1 ends with a double barline already.", new SetBarlineCommand(0, true).Apply(score).Message);
        Assert.Equal("LightLight Regular", EndLines(score));
    }

    [Fact]
    public void TheWindow_OpensOnTheCursorsBarAndItsLine_AndSetsTheChosenLine()
    {
        using var screen = new EditorScreen(new EditorSong(Open(), "", SongPlace.New, [], []));
        var tool = EditorTools.Registry.ForAction(EditorAction.Barline)!;
        Assert.Equal([("bar", "1"), ("type", "Normal")], tool.StartWith!(screen));

        var values = new ToolValues(tool.StartWith!(screen).ToDictionary(pair => pair.Key, pair => pair.Text)).With("type", "Double");
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal("LightLight Regular", EndLines(screen.Score));
        Assert.Equal("Double", tool.StartWith!(screen).Single(pair => pair.Key == "type").Text);
    }

    [Fact]
    public void ADuplicatedSection_KeepsItsDoubleBarline()
    {
        var score = Open();
        Assert.True(new SetBarlineCommand(0, true).Apply(score).Success);
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "Verse")).Apply(score).Success);

        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);

        Assert.Equal("LightLight", EndLines(score).Split(' ')[0]);
        Assert.True(SetBarlineCommand.IsDouble(score.MasterBars[3]));
    }
}
