using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-U09-009: the bend and whammy graphs work with the keyboard and say their points.</summary>
public class BendGraphKeyTests
{
    private static BendGraphEditor Editor(string curve = "0:0 30:6 60:0", int lowest = 0)
    {
        var editor = new BendGraphEditor(new BendGraph(lowest, 12));
        editor.SetCurve(BendGraph.TryParse(curve, out var points) ? points : []);
        return editor;
    }

    [Fact]
    public void LeftAndRight_ChooseAPoint_AndSayIt()
    {
        var editor = Editor();

        Assert.Equal("Point 1 of 3, at the start, 0 tones", editor.ChosenText);
        Assert.Equal("Point 1 of 3, at the start, 0 tones", editor.Choose(-1));
        Assert.Equal("Point 2 of 3, half way, 1 1/2 tones", editor.Choose(1));
        Assert.Equal("Point 3 of 3, at the end, 0 tones", editor.Choose(1));
        Assert.Equal("Point 3 of 3, at the end, 0 tones", editor.Choose(1));
    }

    [Fact]
    public void UpAndDown_MoveTheChosenPointByAQuarterTone()
    {
        var editor = Editor();
        int changes = 0;
        editor.Changed += () => changes++;
        editor.Choose(1);

        Assert.Equal("Point 2 of 3, half way, 1 1/4 tones", editor.RaiseChosen(-1));
        Assert.Equal("Point 2 of 3, half way, 1 1/2 tones", editor.RaiseChosen(1));
        Assert.Equal("0:0 30:6 60:0", editor.Graph.ToText());
        Assert.Equal(2, changes);
    }

    [Fact]
    public void CtrlLeftAndRight_MoveTheChosenPointInTime_ButNotTheStart()
    {
        var editor = Editor();

        Assert.Equal("Point 1 of 3, at the start, 0 tones", editor.ShiftChosen(1));
        editor.Choose(1);

        Assert.Equal("Point 2 of 3, step 7 of 12, 1 1/2 tones", editor.ShiftChosen(1));
        Assert.Equal("0:0 35:6 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void Space_AddsAPointAfterTheChosenOne_AndChoosesIt()
    {
        var editor = Editor("0:0 60:4");

        Assert.Equal("Point 2 of 3, half way, 1/2 tone", editor.AddAfterChosen());
        Assert.Equal("Point 3 of 4, three quarters of the way, 1/2 tone", editor.AddAfterChosen());
        Assert.Equal("A curve keeps at most four points.", editor.AddAfterChosen());
        Assert.Equal("0:0 30:2 45:2 60:4", editor.Graph.ToText());
    }

    [Fact]
    public void Space_SaysWhenThereIsNoRoom()
    {
        var editor = Editor("0:0 5:4 60:4");

        Assert.Equal("No room for a point here.", editor.AddAfterChosen());
        editor.Choose(1);
        editor.Choose(1);
        Assert.Equal("No point can be added after the end of the note.", editor.AddAfterChosen());
        Assert.Equal("0:0 5:4 60:4", editor.Graph.ToText());
    }

    [Fact]
    public void Delete_TakesTheChosenPointOff_ButNotTheFirstOrLast()
    {
        var editor = Editor();

        Assert.Equal("The first and last points stay.", editor.DeleteChosen());
        editor.Choose(1);

        Assert.Equal("Point 1 of 2, at the start, 0 tones", editor.DeleteChosen());
        Assert.Equal("0:0 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void APresetWithFewerPoints_KeepsAPointChosen()
    {
        var editor = Editor();
        editor.Choose(1);
        editor.Choose(1);

        editor.LoadPreset(BendGraphPreset.All.Single(preset => preset.Name == "Release"));

        Assert.Equal("Point 2 of 2, at the end, 0 tones", editor.ChosenText);
    }

    [Fact]
    public void AHeightBelowTheNote_IsSaidAsDown()
    {
        var editor = Editor("0:0 15:-4 60:0", lowest: -12);

        Assert.Equal("Point 2 of 3, a quarter of the way, 1 tone down", editor.Choose(1));
    }

    [Fact]
    public void TheGraph_TakesTheKeyboard_WithAFocusFrame_AndLeavesTabEnterAndInsertAlone()
    {
        string code = AppSource.File("BendGraphControl.cs");

        Assert.Contains("Focusable = true;", code);
        Assert.Contains("SetResourceReference(FocusVisualStyleProperty, \"ListFocus\");", code);
        string keys = AppSource.Method(code, "protected override void OnKeyDown(") + AppSource.Method(code, "private string? Step(");
        foreach (string key in new[] { "Key.Left", "Key.Right", "Key.Up", "Key.Down", "Key.Space", "Key.Delete" })
        {
            Assert.Contains(key, keys);
        }

        Assert.DoesNotContain("Key.Tab", code);
        Assert.DoesNotContain("Key.Enter", code);
        Assert.DoesNotContain("Key.Insert", code);
    }

    [Fact]
    public void ThePointIsSaidOnALiveLine_AlsoAfterAPreset()
    {
        string method = AppSource.Method(AppSource.File("ToolDialog.Graph.cs"), "private (FrameworkElement, Control, Func<string>, Action<string>) MakeCurve(");

        Assert.Contains("LiveText.SetAnnounces(pointLine, true);", method);
        Assert.Contains("LiveText.SayAgain(pointLine, editor.ChosenText);", method);
    }
}
