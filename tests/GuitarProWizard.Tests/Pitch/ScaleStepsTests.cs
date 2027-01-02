using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Own scales: the steps, the copy of a scale, hearing it, and the line My scales… of every scale list.</summary>
public class ScaleStepsTests
{
    [Fact]
    public void EveryBuiltInScale_IsTheSameBothWays()
    {
        Assert.All(ScaleTable.All, scale => Assert.Equal((scale.Mask, ""), ScaleSteps.Parse(ScaleSteps.Format(scale))));
        Assert.Equal("2 2 1 2 2 2 1", ScaleSteps.Format(ScaleTable.All[0]));
        Assert.Equal(ScaleTable.All[0].Mask, ScaleSteps.Parse("2,2,1-2 2  2 1").Mask);
    }

    [Theory]
    [InlineData("2 2 1 2 2 2", "The steps add up to 11. They must add up to 12, an octave.")]
    [InlineData("2 2 1 2 2 2 2", "The steps add up to 13. They must add up to 12, an octave.")]
    [InlineData("2 0 10", "0 is no step: type numbers from 1 to 11 with spaces between them.")]
    [InlineData("12", "12 is no step: type numbers from 1 to 11 with spaces between them.")]
    [InlineData("2 W 1", "W is no step: type numbers from 1 to 11 with spaces between them.")]
    [InlineData(" ", "Type the steps of the scale, such as 2 2 1 2 2 2 1.")]
    public void AWrongPattern_IsExplained(string text, string problem) => Assert.Equal((0, problem), ScaleSteps.Parse(text));

    [Fact]
    public void ACopy_HasAFreeName()
    {
        using var folder = new TempFolder("scalesteps");
        var store = new CustomScaleStore(folder.Path);

        Assert.Equal("Lydian (2)", store.CopyNameOf("Lydian"));
        Assert.Equal("", store.Save("Lydian (2)", ScaleTable.Find("Lydian")!.Mask));
        Assert.Equal("Lydian (3)", store.CopyNameOf("Lydian"));
        Assert.Equal(CustomScaleStore.LongestName, store.CopyNameOf(new string('x', CustomScaleStore.LongestName)).Length);
    }

    [Fact]
    public void Hear_PlaysUpAndDown_ASecondPressStops_AndAMissingDeviceIsNamed()
    {
        var major = new ScaleChoice(ScaleTable.All[0], 2);
        Assert.Equal([62, 64, 66, 67, 69, 71, 73, 74, 73, 71, 69, 67, 66, 64, 62], ScaleHearing.PitchesOf(major));
        int plays = 0;
        int stops = 0;
        var hearing = new ScaleHearing(_ => plays++, () => stops++);

        hearing.Press(major);
        Assert.Equal((1, 0, "Stop"), (plays, stops, hearing.ButtonText));
        hearing.Press(major);
        Assert.Equal((1, 1, "Hear"), (plays, stops, hearing.ButtonText));

        const string NoDevice = "No speakers were found.";
        ScaleHearing? silent = null;
        silent = new ScaleHearing(_ => silent!.Ended(NoDevice), () => { });
        silent.Press(major);
        Assert.Equal((false, NoDevice), (silent.IsPlaying, silent.Line));
    }

    [Fact]
    public void EveryScaleList_EndsWithTheLineThatOpensMyScales()
    {
        var lists = EditorTools.Registry.All.SelectMany(tool => tool.Fields).Where(field => ScaleCatalog.IsScaleList(field.CurrentChoices())).ToList();

        Assert.True(lists.Count >= 8);
        Assert.All(lists, field => Assert.Equal(ScaleCatalog.MyScalesLine, field.ShownChoices()[^1]));
        Assert.Contains("field.ShownChoices()", AppSource.Method(AppSource.File("ToolDialog.xaml.cs"), "Action<string>) MakeChoice(ToolField field"));
        Assert.Contains("ScaleCatalog.MyScalesLine", AppSource.File("ViewModels", "FretboardPaneViewModel.cs"));
        Assert.Contains("ScaleCatalog.MyScalesLine", AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs"));
        Assert.All(EditorTools.Registry.ForId("chord-builder")!.Fields, field => Assert.DoesNotContain(ScaleCatalog.MyScalesLine, field.ShownChoices()));
        string[] otherList = ["Up", "Down"];
        Assert.Same(otherList, ScaleCatalog.WithMyScalesLine(otherList));
    }

    [Fact]
    public void AfterMyScales_TheNewScaleIsChosen_ElseTheOldOneStays()
    {
        string[] choices = ["Song key", "Major", "My minor"];

        Assert.Equal("My minor", ScaleCatalog.ChoiceAfterMyScales(choices, "my minor", "Major"));
        Assert.Equal("Major", ScaleCatalog.ChoiceAfterMyScales(choices, null, "Major"));
        Assert.Equal("Song key", ScaleCatalog.ChoiceAfterMyScales(choices, null, "Deleted"));
        Assert.Contains("already a name in the scale lists", CustomScaleStore.ProblemOfSave("My scales…", ScaleTable.All[0].Mask));
    }
}
