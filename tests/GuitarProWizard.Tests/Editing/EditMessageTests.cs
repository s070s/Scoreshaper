using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What the message line says after an edit from a key, a button, a pane or the Details panel (SS-QB-C13-B11).</summary>
public class EditMessageTests
{
    [Fact]
    public void ASuccessWithASentence_ShowsItAsAPlainNotice()
    {
        var result = EditResult.Done([0]) with { Message = "The notes stay where they were." };

        Assert.Equal(new EditMessage("The notes stay where they were.", false), EditMessage.Of(result));
    }

    [Fact]
    public void ASuccessWithoutASentence_ClearsTheLine()
    {
        Assert.Equal(new EditMessage("", false), EditMessage.Of(EditResult.Done([0])));
    }

    [Fact]
    public void ARefusal_ShowsItsSentenceAsAnError()
    {
        Assert.Equal(new EditMessage("No.", true), EditMessage.Of(EditResult.Refused("No.")));
    }
}
