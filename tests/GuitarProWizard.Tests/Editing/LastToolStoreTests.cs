using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class LastToolStoreTests
{
    private const string OneGuitar = "\\title \"Last\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    private static EditorScreen OpenSelected()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    // The dialog answers: "3" bars on OK, or null for Cancel.
    private static ToolRunner Runner(string folder, bool isOk) =>
        new(new ToolSettingsStore(folder), request => isOk ? request.Values.With("count", "3") : null);

    [Fact]
    public void Ok_RecordsTheToolAndItsSettings_CancelAndRefusalLeaveTheRecordAlone()
    {
        using var folder = new TempFolder("last");
        var screen = OpenSelected();
        var runner = Runner(folder.Path, isOk: true);
        Assert.Null(runner.Last.Last);

        runner.Run(ToolTestSamples.Insert, screen);

        Assert.Equal("sample-insert", runner.Last.Last!.ToolId);
        Assert.Equal(3, runner.Last.Last.Values.Int("count"));

        var cancelling = Runner(folder.Path, isOk: false);
        cancelling.Run(ToolTestSamples.Insert, screen);
        Assert.Null(cancelling.Last.Last);

        screen.Selection.Clear();
        Assert.False(runner.Run(ToolTestSamples.Insert, screen).Success);
        Assert.Equal("sample-insert", runner.Last.Last.ToolId);
    }

    [Fact]
    public void RepeatLast_RunsTheSameToolWithTheSameSettings_OnANewSelection_AsOneUndoStep()
    {
        using var folder = new TempFolder("last");
        var screen = OpenSelected();
        var runner = Runner(folder.Path, isOk: true);
        var registry = ToolTestSamples.Registry();
        runner.Run(ToolTestSamples.Insert, screen);
        int barsAfterFirstRun = screen.Score.MasterBars.Count;
        screen.Selection.Clear();
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);

        var result = runner.RepeatLast(screen, registry);

        Assert.True(result.Success);
        Assert.Equal(barsAfterFirstRun + 3, screen.Score.MasterBars.Count);
        Assert.Equal(2, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(barsAfterFirstRun, screen.Score.MasterBars.Count);
    }

    [Fact]
    public void RepeatLast_NothingRunYet_OrNothingSelected_IsRefusedAndChangesNothing()
    {
        using var folder = new TempFolder("last");
        var screen = OpenSelected();
        var runner = Runner(folder.Path, isOk: true);
        var registry = ToolTestSamples.Registry();

        Assert.False(runner.RepeatLast(screen, registry).Success);

        runner.Run(ToolTestSamples.Insert, screen);
        screen.Selection.Clear();
        Assert.False(runner.RepeatLast(screen, registry).Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
