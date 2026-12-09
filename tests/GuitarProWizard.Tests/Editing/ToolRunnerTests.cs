using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolRunnerTests
{
    private const string OneGuitar = "\\title \"Tool\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    private static readonly IReadOnlyList<ToolField> Fields = [ToolField.Number("bar", "Bar", 1, 1, 2)];

    // The sample tool puts an empty bar before the bar the setting names: one command, so one undo step.
    private static readonly EditorTool Sample = new("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
        (screen, values) => screen.Apply(new InsertBarsCommand(values.Int("bar") - 1, 1)))
    {
        Fields = Fields,
        Preview = (_, values) => $"A bar goes in before bar {values.Int("bar")}.",
    };

    private static EditorScreen OpenSelected()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static int BarCount(EditorScreen screen) => screen.Score.MasterBars.Count;

    [Fact]
    public void Ok_RunsTheToolAsOneUndoStep_AndUndoRestoresTheSong()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("bar", "2"));

        var result = runner.Run(Sample, screen);

        Assert.True(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(3, BarCount(screen));
        screen.Undo();
        Assert.Equal(2, BarCount(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_ChangesNothing_AndRemembersNothing()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var store = new ToolSettingsStore(folder.Path);
        var runner = new ToolRunner(store, _ => null);

        var result = runner.Run(Sample, screen);

        Assert.True(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(2, BarCount(screen));
        Assert.Equal(1, store.Load(Sample).Int("bar"));
    }

    [Fact]
    public void Dialog_OpensWithTheRememberedSettings_AndShowsThePreview()
    {
        using var folder = new TempFolder("tools");
        var store = new ToolSettingsStore(folder.Path);
        store.Save("sample", new ToolValues(new Dictionary<string, string> { ["bar"] = "2" }));
        ToolRequest? seen = null;
        var runner = new ToolRunner(store, request =>
        {
            seen = request;
            return null;
        });

        runner.Run(Sample, OpenSelected());

        Assert.Equal(2, seen!.Values.Int("bar"));
        Assert.Equal("A bar goes in before bar 2.", seen.Preview(seen.Values));
    }

    [Fact]
    public void Ok_RemembersTheChosenSettingsForTheNextRun()
    {
        using var folder = new TempFolder("tools");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("bar", "2"));

        runner.Run(Sample, OpenSelected());

        Assert.Equal(2, new ToolSettingsStore(folder.Path).Load(Sample).Int("bar"));
    }

    [Fact]
    public void NothingSelected_IsRefusedWithoutAskingOrChanging()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        screen.Selection.Clear();
        bool wasAsked = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            wasAsked = true;
            return request.Values;
        });

        var result = runner.Run(Sample, screen);

        Assert.False(result.Success);
        Assert.False(wasAsked);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ToolWithoutSettings_RunsAtOnce_WithNoDialog()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var tool = Sample with { Fields = [], Run = (target, _) => target.Apply(new InsertBarsCommand(0, 1)) };
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => throw new InvalidOperationException("no dialog expected"));

        var result = runner.Run(tool, screen);

        Assert.True(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
