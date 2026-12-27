using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Keys that are held down, and keys pressed while something beside the music has the keyboard.</summary>
public class HeldAndBesideKeyTests
{
    [Theory]
    [InlineData(BesidePlace.Slider, EditorAction.PlayPause, "Space", false, true)]
    [InlineData(BesidePlace.OverviewStrip, EditorAction.Undo, "Z", false, true)]
    [InlineData(BesidePlace.Button, EditorAction.Redo, "Y", false, true)]
    [InlineData(BesidePlace.Button, EditorAction.PlayPause, "Space", false, false)]
    [InlineData(BesidePlace.Slider, EditorAction.NextBar, "Right", false, false)]
    [InlineData(BesidePlace.Slider, EditorAction.Undo, "Z", true, false)]
    [InlineData(BesidePlace.Slider, EditorAction.PlayPause, "Space", true, true)]
    [InlineData(BesidePlace.Elsewhere, EditorAction.Undo, "Z", false, false)]
    public void TheWindowRunsAKey_BesideTheMusic(BesidePlace place, EditorAction action, string keyName, bool isDragging, bool runs)
    {
        Assert.Equal(runs, KeyOwnership.RunsBesideTheMusic(place, action, keyName, isDragging));
    }

    [Theory]
    [InlineData(EditorAction.PlayPause, true)]
    [InlineData(EditorAction.Fret, true)]
    [InlineData(EditorAction.Letter, true)]
    [InlineData(EditorAction.ToggleLoop, true)]
    [InlineData(EditorAction.TapTempo, true)]
    [InlineData(EditorAction.StopPlay, true)]
    [InlineData(EditorAction.PlaySelection, true)]
    [InlineData(EditorAction.ToggleMetronome, true)]
    [InlineData(EditorAction.ToggleCountIn, true)]
    [InlineData(EditorAction.SwitchPianoRoll, true)]
    [InlineData(EditorAction.ToggleFullScreen, true)]
    [InlineData(EditorAction.Dot, true)]
    [InlineData(EditorAction.Tie, true)]
    [InlineData(EditorAction.EnterNote, true)]
    [InlineData(EditorAction.InsertBar, true)]
    [InlineData(EditorAction.DeleteBar, true)]
    [InlineData(EditorAction.ChopNotes, true)]
    [InlineData(EditorAction.NextBeat, false)]
    [InlineData(EditorAction.Undo, false)]
    [InlineData(EditorAction.Redo, false)]
    [InlineData(EditorAction.ZoomIn, false)]
    [InlineData(EditorAction.ShorterNote, false)]
    [InlineData(EditorAction.LongerNote, false)]
    public void AHeldKey_ActsOnce_OrRepeats(EditorAction action, bool once)
    {
        Assert.Equal(once, EditorKeys.ActsOncePerPress(action));
    }

    [Fact]
    public void EveryKeyOfTheEverywhereGroup_ActsOncePerPress()
    {
        Assert.All(AppKeys.All.Where(key => key.Group == AppKeys.EverywhereGroup), key => Assert.True(AppKeys.ActsOncePerPress(key.KeyName, key.Ctrl)));
    }

    [Theory]
    [InlineData("F1", false, true)]
    [InlineData("D2", true, true)]
    [InlineData("OemQuestion", true, true)]
    [InlineData("F5", false, true)]
    [InlineData("Return", true, true)]
    [InlineData("O", true, true)]
    [InlineData("S", true, true)]
    [InlineData("Z", true, false)]
    [InlineData("Down", false, false)]
    public void AHeldWindowKey_ActsOnce_OrRepeats(string keyName, bool ctrl, bool once)
    {
        Assert.Equal(once, AppKeys.ActsOncePerPress(keyName, ctrl));
    }

    [Fact]
    public void AScaleThatIsGoneFromTheList_GivesWayToTheSongsKey()
    {
        Assert.Equal(PaneHighlight.SongKey, PaneHighlight.StillListed("No such scale"));
        Assert.Equal("Major", PaneHighlight.StillListed("Major"));
        Assert.Equal(PaneHighlight.Off, PaneHighlight.StillListed(PaneHighlight.Off));
    }
}
