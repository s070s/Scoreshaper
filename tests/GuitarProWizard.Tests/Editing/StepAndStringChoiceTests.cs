using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>One list of scale steps (SS-QB9-C07-C04) and one highest string number (SS-QB9-C03-C05).</summary>
public sealed class StepAndStringChoiceTests
{
    private const int Tritone = 6;

    [Fact]
    public void BothWindowsTakeTheStepsFromOneList()
    {
        Assert.Equal(["1", "b2", "2", "b3", "3", "4", "#4/b5", "5", "b6", "6", "b7", "7"], ScaleText.StepChoices);
        Assert.Contains("ScaleText.StepChoices", AppSource.File("MyScalesWindow.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("ScaleText.StepChoices", AppSource.File("ToolDialog.Slots.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryNameTheFretboardGivesTheSixthStep_IsPartOfTheButtonsName()
    {
        foreach (var scale in ScaleTable.All.Where(scale => scale.Intervals.Contains(Tritone)))
        {
            string name = ScaleText.Degrees(scale)[scale.Intervals.ToList().IndexOf(Tritone)];
            Assert.Contains(name, ScaleText.StepChoices[Tritone], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheToolsTakeStringNumbersUpToTheSameConstant()
    {
        var fields = RefretTool.Fields.Concat(TechniqueRangeTool.Fields).Where(field => field.Key.EndsWith("String", StringComparison.Ordinal))
            .Concat(RollGuitarTools.StringFields);

        Assert.All(fields, field => Assert.Equal(Tunings.HighestStringNumber, field.Max));
        Assert.Equal(Tunings.HighestStringNumber, StrumRhythm.MostStrings);
    }
}
