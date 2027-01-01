using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The roll's menu key stays on the roll, a held tool ends with its own key, and the roll's tools and the Rest button are wired as they must be.</summary>
public class RollMenuKeyAndHeldToolTests
{
    private const double ViewWidth = 800;
    private const double ViewHeight = 400;

    [Theory]
    [InlineData(-3000, 200, RollViewport.KeyColumnWidth, 200)]
    [InlineData(5000, 200, ViewWidth, 200)]
    [InlineData(300, -500, 300, RollViewport.RulerHeight)]
    [InlineData(300, 5000, 300, ViewHeight)]
    [InlineData(300, 200, 300, 200)]
    public void APointOutOfSight_IsMovedIntoTheGrid(double x, double y, double expectedX, double expectedY)
    {
        var view = new RollViewport { Width = ViewWidth, Height = ViewHeight };

        Assert.Equal((expectedX, expectedY), view.PointInGrid(x, y));
    }

    [Fact]
    public void AGridWithoutHeight_GivesThePointBelowTheRuler()
    {
        var view = new RollViewport { Width = ViewWidth, Height = 0 };

        Assert.Equal((300, RollViewport.RulerHeight), view.PointInGrid(300, 5000));
    }

    [Fact]
    public void AHeldTool_EndsWithTheKeyThatSwitchedItOn_AndWithNoOther()
    {
        var held = new RollHeldTool();

        Assert.True(held.Hold(RollTool.Erase, "X"));
        Assert.False(held.Hold(RollTool.Erase, "X"));
        Assert.False(held.KeyUp("Y"));
        Assert.Equal(RollTool.Erase, held.Tool);
        Assert.True(held.KeyUp("X"));
        Assert.Null(held.Tool);
        Assert.False(held.KeyUp("X"));
    }

    [Fact]
    public void TheRollView_HandsTheKeyNameDownAndUp_AndKeepsTheMenuOnTheRoll()
    {
        string view = AppSource.File("PianoRollView.xaml.cs");

        Assert.Contains("model.RunRollKey(row, PressedKey.Of(eventArgs).ToString())", view);
        Assert.Contains("Model?.ReleaseHeldTool(PressedKey.Of(eventArgs).ToString());", view);
        Assert.Contains("MenuAnchor = View.PointInGrid(x, y);", AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs"));
    }

    [Fact]
    public void ToolsAndMenuLinesOfTheRoll_LetTheSongPlayOn_AfterAChangeWithoutAWindow()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.PianoRoll.cs");

        Assert.Contains("public void RunTool(EditorAction action) => RunFromRoll(() => RunMenuLine(action));", editor);
        Assert.Contains("RunRollMenu(entry);", editor);
        Assert.Contains("public void RunRollMenu(MenuEntry entry) => RunFromRoll(() => RunMenu(entry));", editor);
        Assert.Contains("screen.History.SongRevision != revision && !toolRunner.OpenedWindow", editor);
        Assert.Contains("host.RunRollMenu(line.Editor);", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
    }

    [Fact]
    public void TheRestButton_EntersTheHeldChordFirst_AndTheStampIsHeardWithEnterToo()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");
        string rest = AppSource.Method(editor, "private void RestFromToolbar(");

        Assert.Contains("() => RestFromToolbar()", editor);
        Assert.True(rest.IndexOf("EnterHeldMidiChord();", StringComparison.Ordinal) < rest.IndexOf("current.Rest()", StringComparison.Ordinal));
        Assert.Contains("EnterHeldMidiChord();", rest);
        Assert.Contains("host.HearChord(", AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs"), "private bool PlaceStampByKey("));
    }
}
