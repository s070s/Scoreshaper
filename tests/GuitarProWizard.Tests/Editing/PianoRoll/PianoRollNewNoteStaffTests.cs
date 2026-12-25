using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;
using static GuitarProWizard.Tests.Editing.PianoRoll.PianoRollTwoStaffRig;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>R1-C11-001, part B (BR-GC21): a new note drawn on a piano with two staves goes to the staff of its hand, split at middle C.</summary>
public class PianoRollNewNoteStaffTests
{
    private const int LowC = 48;
    private const int LowD = 50;
    private const int Inside = 240;
    private const int B3 = 59;
    private const int MiddleC = 60;

    private static Dictionary<string, string> Content(PianoRollTwoStaffRig rig) => EditTestHelper.SavedContent(rig.Screen.Score);

    [Fact]
    public void ADrawnC3_WithTheUpperStaffEdited_GoesToTheLowerStaff_WhichTheRollThenEdits()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        var before = Content(rig);

        rig.Draw(0, LowC);

        Assert.Equal("48 48 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
        Assert.Equal(Lower, rig.Sync.StaffIndex);
        Assert.Equal(Lower, rig.Screen.Cursor.StaffIndex);
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void ADrawnMiddleC_WithTheLowerStaffEdited_GoesToTheUpperStaff()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        GoLower(rig.Screen);
        var before = Content(rig);

        rig.Draw(Quarter, MiddleC);

        Assert.Equal("72 60 64 -", Notes(rig.Screen, Upper, 0));
        Assert.Equal("- 48 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Equal(Upper, rig.Sync.StaffIndex);
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void ANoteDraggedFromC4ToB3_StaysInItsStaff()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        rig.Draw(Quarter, MiddleC);

        rig.Draw(Quarter + Inside, MiddleC, toPitch: B3);

        Assert.Equal("72 59 64 -", Notes(rig.Screen, Upper, 0));
        Assert.Equal("- 48 - 43", Notes(rig.Screen, Lower, 0));
    }

    [Fact]
    public void ADoubleClickWithTheSelectTool_DrawsInTheStaffOfTheHand()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(), RollTool.Select);

        rig.Draw(0, LowC, clickCount: 2);

        Assert.Equal("48 48 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
    }

    [Fact]
    public void ABrushStroke_StaysInTheStaffWhereItBegan()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(), RollTool.Brush);
        GoLower(rig.Screen);
        var before = Content(rig);

        rig.Draw(Quarter, MiddleC, toTick: 3 * Quarter, toPitch: B3);

        Assert.Equal("- 48 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Contains("60", Notes(rig.Screen, Upper, 0));
        Assert.Contains("59", Notes(rig.Screen, Upper, 0));
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void AStampedChord_GoesAsAWhole_ByTheClickedPitch()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(), RollTool.Stamp);
        var before = Content(rig);

        rig.Draw(0, B3);

        var stamped = BeatAt(rig.Screen, Lower, 0, 0).Notes.Select(note => (int)note.RealValue).Order().ToList();
        Assert.Equal([59, 63, 66], stamped);
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void AChordStampedWithEnter_GoesToTheStaffOfThePitchAtTheMouse()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(), RollTool.Stamp);
        rig.ReadyGestures();
        rig.Gestures.Move(rig.X(0), rig.Y(LowC), RollModifiers.None);

        var pitch = rig.Gestures.StampPitchAtPointer();
        Assert.Equal(LowC, pitch);
        Assert.True(rig.Sync.ChangeToStaffOfHand(pitch!.Value, 0));
        rig.ReadyGestures();
        rig.Apply(rig.Gestures.PlaceStampAtPointer()!);

        Assert.Equal(3, BeatAt(rig.Screen, Lower, 0, 0).Notes.Count);
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
    }

    [Theory]
    [InlineData(RollTool.Select, RollModifiers.None)]
    [InlineData(RollTool.Erase, RollModifiers.None)]
    [InlineData(RollTool.Cut, RollModifiers.None)]
    [InlineData(RollTool.Pencil, RollModifiers.Ctrl)]
    public void APressThatDrawsNoNote_AsksForNoStaff(RollTool tool, RollModifiers modifiers)
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(), tool);
        rig.ReadyGestures();

        Assert.Null(rig.Gestures.NewNotePitchAt(rig.X(0), rig.Y(LowC), RollButton.Left, modifiers, 1));
    }

    [Fact]
    public void AGuitarTrackWithTwoStaves_DrawsInTheEditedStaff()
    {
        using var rig = new PianoRollTwoStaffRig(OpenSong(TwoStaffGuitar));

        rig.Draw(Quarter, LowC);

        Assert.Equal(Upper, rig.Sync.StaffIndex);
        Assert.Contains("48", Notes(rig.Screen, Upper, 0));
        Assert.DoesNotContain("48", Notes(rig.Screen, Lower, 0));
    }

    [Fact]
    public void APianoWithOneStaff_DrawsThereAsBefore()
    {
        using var rig = new PianoRollTwoStaffRig(OpenSong(Piano));

        rig.Draw(Quarter, LowD);

        Assert.Single(rig.Screen.Score.Tracks[0].Staves);
        Assert.Contains("50", Notes(rig.Screen, Upper, 0));
    }
}
