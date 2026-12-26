using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The roll's note menu on a drum track (QA-L14-011): the pitch-curve and string-only lines are greyed out, the other lines stay usable.</summary>
public class RollDrumMenuTests
{
    [Theory]
    [InlineData(EditorAction.RampNote)]
    [InlineData(EditorAction.TensionCurve)]
    [InlineData(EditorAction.VibratoQuick)]
    [InlineData(EditorAction.CopyCurve)]
    [InlineData(EditorAction.NaturalHarmonic)]
    [InlineData(EditorAction.SlapAndPop)]
    public void CurveAndStringLines_AreGreyedOutOnADrumTrack_ButNotOnAStringTrack(EditorAction action)
    {
        Assert.True(RollDrumMenu.IsGreyedOut(action, isDrumTrack: true));
        Assert.False(RollDrumMenu.IsGreyedOut(action, isDrumTrack: false));
    }

    [Fact]
    public void OtherLines_StayUsableOnADrumTrack()
    {
        Assert.False(RollDrumMenu.IsGreyedOut(EditorAction.SetVelocity, isDrumTrack: true));
        Assert.False(RollDrumMenu.IsGreyedOut(EditorAction.SplitAtGrid, isDrumTrack: true));
        Assert.False(RollDrumMenu.IsGreyedOut(null, isDrumTrack: true));
    }

    [Theory]
    [InlineData(RollTool.Point)]
    [InlineData(RollTool.Stamp)]
    [InlineData(RollTool.Cut)]
    [InlineData(RollTool.Brush)]
    public void ASavedToolThatNeedsPitches_BecomesThePencilOnADrumTrack_ButStaysOnAPitchedTrack(RollTool saved)
    {
        Assert.Equal(RollTool.Pencil, RollDrumMenu.ToolOn(saved, isDrumTrack: true));
        Assert.Equal(saved, RollDrumMenu.ToolOn(saved, isDrumTrack: false));
    }

    [Theory]
    [InlineData(RollTool.Pencil)]
    [InlineData(RollTool.Select)]
    [InlineData(RollTool.Erase)]
    public void TheOtherTools_StayOnADrumTrack(RollTool saved) => Assert.Equal(saved, RollDrumMenu.ToolOn(saved, isDrumTrack: true));

    [Fact]
    public void Point_OnAFoldedRoll_IsSelect_AndComesBackUnfolded()
    {
        Assert.Equal(RollTool.Select, RollDrumMenu.ToolOn(RollTool.Point, isDrumTrack: false, isFolded: true));
        Assert.Equal(RollTool.Point, RollDrumMenu.ToolOn(RollTool.Point, isDrumTrack: false, isFolded: false));
        Assert.Equal(RollTool.Pencil, RollDrumMenu.ToolOn(RollTool.Point, isDrumTrack: true, isFolded: true));
    }
}
