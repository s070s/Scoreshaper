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
}
