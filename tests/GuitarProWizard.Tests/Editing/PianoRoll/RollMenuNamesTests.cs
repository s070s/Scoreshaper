using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>One name for one command (QA-L14-012): a button or menu line carries the name of its tool.</summary>
public class RollMenuNamesTests
{
    [Theory]
    [InlineData(EditorAction.SetVelocity, "Velocity…")]
    [InlineData(EditorAction.SetLength, "Length…")]
    public void SideButtonsThatOpenAWindow_AreMarkedWithTheEllipsis(EditorAction action, string label)
    {
        var button = RollSideBar.Offered.Single(offered => offered.Action == action);

        Assert.Equal(label, button.Label);
        Assert.NotEmpty(EditorTools.Registry.ForAction(action)!.Fields);
        Assert.False(button.RunsRollLine);
    }

    [Fact]
    public void RemoveDuplicatesButton_AndThePlayMenuLine_UseTheNamesOfTheirTools()
    {
        var button = RollSideBar.Offered.Single(offered => offered.Action == EditorAction.RemoveDuplicates);

        Assert.Equal(EditorTools.Registry.ForAction(EditorAction.RemoveDuplicates)!.Label, button.Label);
        Assert.Equal("Hear notes while entering them", EditorMenuBar.HearNotesLine);
    }
}
