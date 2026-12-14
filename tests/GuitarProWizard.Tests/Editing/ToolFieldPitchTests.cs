using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolFieldPitchTests
{
    [Fact]
    public void ANoteAboveTheMidiRange_IsAnsweredWithAPickerSentence()
    {
        var field = ToolField.Pitch("highest", "Highest note", "E4");

        Assert.Equal("Highest note: pick a note up to G9.", field.Problem("B9"));
        Assert.Equal("", field.Problem("G9"));
    }
}
