using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>One name for one command (QA-L14-012): a button or menu line carries the name of its tool.</summary>
public class RollMenuNamesTests
{
    [Fact]
    public void RemoveDuplicatesButton_AndThePlayMenuLine_UseTheNamesOfTheirTools()
    {
        var button = RollSideBar.Offered.Single(offered => offered.Action == EditorAction.RemoveDuplicates);

        Assert.Equal(EditorTools.Registry.ForAction(EditorAction.RemoveDuplicates)!.Label, button.Label);
        Assert.Equal("Hear the notes I enter", EditorMenuBar.HearNotesLine);
    }
}
