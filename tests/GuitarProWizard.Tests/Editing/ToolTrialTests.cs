using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolTrialTests
{
    private const string OneGuitar = "\\title \"Trial\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    // Puts an empty bar before the bar the setting names: one command, so one undo step.
    private static readonly EditorTool Sample = new("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
        (screen, values) => screen.Apply(new InsertBarsCommand(values.Int("bar") - 1, 1)))
    {
        Fields = [ToolField.Number("bar", "Bar", 1, 1, 2), ToolField.Choice("do", "Do", "Insert", "Insert", "Save the bar")],
    };

    private static EditorScreen OpenSelected()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static ToolValues Bar(int bar, string action = "Insert") =>
        new(new Dictionary<string, string> { ["bar"] = bar.ToString(System.Globalization.CultureInfo.InvariantCulture), ["do"] = action });

    [Fact]
    public void Try_ShowsTheChange_AndAnotherTryReplacesIt_SoOnlyOneChangeIsEverInTheSong()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);

        Assert.True(trial.Try(Bar(1)).Success);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.True(trial.Try(Bar(2)).Success);

        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Keep_WithTheShownSettings_LeavesTheChangeAsOneUndoStep_AndWithOtherSettingsTakesItBack()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);
        trial.Try(Bar(1));

        Assert.False(trial.Keep(Bar(2)));
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(0, screen.History.UndoSteps);

        trial.Try(Bar(1));
        Assert.True(trial.Keep(Bar(1)));
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_PutsBackTheSong_TheSelection_AndTheRedoList()
    {
        var screen = OpenSelected();
        screen.Apply(new InsertBarsCommand(0, 1));
        screen.Undo();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        int selectedBefore = screen.Selection.Items.Count;
        var trial = new ToolTrial(screen, Sample);

        trial.Try(Bar(2));
        trial.Cancel();

        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(1, screen.History.RedoSteps);
        Assert.Equal(selectedBefore, screen.Selection.Items.Count);
    }

    [Fact]
    public void ARunThatWouldSaveSomething_IsNeverTried_OnlyRunOnOk()
    {
        var screen = OpenSelected();
        var trial = new ToolTrial(screen, Sample);

        Assert.False(ToolTrial.CanTry(Sample, Bar(1, "Save the bar")));
        Assert.False(trial.Try(Bar(1, "Save the bar")).Success);
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.False(trial.Keep(Bar(1, "Save the bar")));
    }
}
