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
        Assert.True(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Drums));
        Assert.False(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Strings));
    }

    [Theory]
    [InlineData(EditorAction.ChangeStringUp)]
    [InlineData(EditorAction.ChangeStringDown)]
    [InlineData(EditorAction.MoveToString)]
    [InlineData(EditorAction.SetFret)]
    [InlineData(EditorAction.HammerPullOff)]
    [InlineData(EditorAction.PalmMute)]
    [InlineData(EditorAction.LetRing)]
    [InlineData(EditorAction.DeadNote)]
    [InlineData(EditorAction.NaturalHarmonic)]
    [InlineData(EditorAction.OtherHarmonics)]
    [InlineData(EditorAction.RollTapping)]
    [InlineData(EditorAction.RollTrill)]
    [InlineData(EditorAction.PickStroke)]
    [InlineData(EditorAction.SlapAndPop)]
    public void StringOnlyLines_AreGreyedOutOnADrumTrackAndAPianoTrack(EditorAction action)
    {
        Assert.True(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Drums));
        Assert.True(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Neither));
        Assert.False(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Strings));
    }

    [Theory]
    [InlineData(EditorAction.RollAccent)]
    [InlineData(EditorAction.RollStaccato)]
    [InlineData(EditorAction.RollTremoloPicking)]
    public void AccentStaccatoAndTremoloPicking_AreGreyedOutOnADrumTrackOnly(EditorAction action)
    {
        Assert.True(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Drums));
        Assert.False(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Neither));
    }

    [Theory]
    [InlineData(false, RollTrackKind.Strings, false)]
    [InlineData(false, RollTrackKind.Drums, false)]
    [InlineData(true, RollTrackKind.Strings, true)]
    public void ALineTheEditorHasOff_StaysOff(bool isOnInTheEditor, RollTrackKind track, bool isOn)
    {
        var entry = new MenuEntry("Paste lane values", IsEnabled: isOnInTheEditor);

        Assert.Equal(isOn, RollDrumMenu.IsLineOn(entry, track));
    }

    [Fact]
    public void TheScoreAndTheRoll_DrawTheirMenuLinesWithTheirState()
    {
        string score = AppSource.Method(AppSource.File("EditorView.xaml.cs"), "private MenuItem MenuItemOf(MenuEntry entry)");
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs");

        Assert.Contains("IsEnabled = entry.IsEnabled", score, StringComparison.Ordinal);
        Assert.Contains("IsEnabled = RollDrumMenu.IsLineOn(entry, TrackKind)", roll, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherLines_StayUsableOnADrumTrack()
    {
        Assert.False(RollDrumMenu.IsGreyedOut(EditorAction.SetVelocity, RollTrackKind.Drums));
        Assert.False(RollDrumMenu.IsGreyedOut(EditorAction.SplitAtGrid, RollTrackKind.Drums));
        Assert.False(RollDrumMenu.IsGreyedOut(null, RollTrackKind.Drums));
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

    [Theory]
    [InlineData(EditorAction.SetPitch)]
    [InlineData(EditorAction.BuildChord)]
    [InlineData(EditorAction.FlipUpsideDown)]
    [InlineData(EditorAction.AddGraceNote)]
    [InlineData(EditorAction.Harmonize)]
    [InlineData(EditorAction.ChordProgression)]
    [InlineData(EditorAction.HearStampChord)]
    [InlineData(EditorAction.TieToNext)]
    public void PitchToolsAndTieToNext_AreGreyedOutOnADrumTrack(EditorAction action)
    {
        Assert.True(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Drums));
        Assert.False(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Strings));
    }

    [Theory]
    [InlineData(EditorAction.SetPitch)]
    [InlineData(EditorAction.AddGraceNote)]
    [InlineData(EditorAction.TieToNext)]
    public void TheLinesThatWorkOnAPiano_StayUsableThere(EditorAction action) => Assert.False(RollDrumMenu.IsGreyedOut(action, RollTrackKind.Neither));

}
