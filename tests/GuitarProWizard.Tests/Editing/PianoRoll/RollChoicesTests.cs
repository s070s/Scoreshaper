using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class RollChoicesTests
{
    [Fact]
    public void GridStepNamed_FindsStraightTripletAndDottedSteps()
    {
        Assert.Equal(240, RollChoices.GridStepNamed("1/16").Ticks);
        Assert.Equal(320, RollChoices.GridStepNamed("1/8 triplet").Ticks);
        Assert.Equal(1440, RollChoices.GridStepNamed("1/4 dotted").Ticks);
        Assert.True(RollChoices.GridStepNamed("1/8 triplet").IsTriplet);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1/7")]
    public void GridStepNamed_WithNoKnownName_GivesTheSixteenth(string? name)
    {
        var step = RollChoices.GridStepNamed(name);

        Assert.Equal("1/16", step.Name);
        Assert.Equal(240, step.Ticks);
    }

    [Theory]
    [InlineData(Duration.Whole, 3840)]
    [InlineData(Duration.Half, 1920)]
    [InlineData(Duration.Quarter, 960)]
    [InlineData(Duration.Eighth, 480)]
    [InlineData(Duration.Sixteenth, 240)]
    [InlineData(Duration.ThirtySecond, 120)]
    [InlineData(Duration.SixtyFourth, 60)]
    [InlineData(Duration.DoubleWhole, 7680)]
    [InlineData(Duration.QuadrupleWhole, 15360)]
    public void PencilTicks_IsTheNoteLengthInTicks(Duration length, int expected)
    {
        Assert.Equal(expected, RollChoices.PencilTicks(length));
    }
}
