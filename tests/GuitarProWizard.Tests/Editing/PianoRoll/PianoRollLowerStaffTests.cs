using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.LowerStaffSongs;
using static GuitarProWizard.Tests.Editing.PianoRoll.PianoRollTwoStaffRig;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>R1-C11-001, part A: the roll shows and edits the staff of the cursor, and draws the other staff of the track faintly.</summary>
public class PianoRollLowerStaffTests
{
    private const int LowD = 50;

    // A press inside a note, clear of its resize edges.
    private const int Inside = 240;

    // A one-staff track next to the piano.
    private const string PianoAndBass = Piano + " \\track \"Bass\" \\instrument 33 :4 1.4 1.4 1.4 1.4 | r.1 |";

    private static Dictionary<string, string> Content(PianoRollTwoStaffRig rig) => EditTestHelper.SavedContent(rig.Screen.Score);

    [Fact]
    public void AfterDoubleStaff_TheLowerStaffIsDrawnFaintly()
    {
        using var rig = new PianoRollTwoStaffRig(OpenSong(Piano));

        Assert.True(rig.Screen.Apply(new SetStavesCommand(0, true)).Success);

        Assert.Equal([72, 64, 72, 64], rig.RollPitches());
        Assert.Equal([48, 43, 48, 43], rig.FaintPitches(Lower));
    }

    [Fact]
    public void TheStaffKeys_SwitchTheRoll_AndTheOtherStaffIsTheFaintOne()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());

        rig.Screen.Cursor.NextTrack();

        Assert.Equal(Lower, rig.Sync.StaffIndex);
        Assert.Equal([48, 43, 48, 43], rig.RollPitches());
        Assert.Equal([72, 64, 72, 64], rig.FaintPitches(Upper));
        Assert.Empty(rig.FaintPitches(Lower));

        rig.Screen.Cursor.PreviousTrack();

        Assert.Equal([72, 64, 72, 64], rig.RollPitches());
        Assert.Equal([48, 43, 48, 43], rig.FaintPitches(Lower));
    }

    [Fact]
    public void AClickOnAFaintNoteOfTheOtherStaff_PutsTheCursorThere()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        var faint = RollHitTest.OtherTrackNoteAt(rig.Sync.Model!, rig.Sync.OtherTracks, rig.View, rig.X(Quarter), rig.Y(48));
        Assert.NotNull(faint);

        Assert.True(rig.Sync.ChangeToStaffOf(faint));

        Assert.Equal(Lower, rig.Screen.Cursor.StaffIndex);
        Assert.Equal(1, rig.Screen.Cursor.Beat);
        Assert.Equal([48, 43, 48, 43], rig.RollPitches());
    }

    [Fact]
    public void ATrackWithOneStaff_BringsTheRollBackToItsUpperStaff_WithNoFaintStaffOfItsOwn()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano(PianoAndBass));
        GoLower(rig.Screen);

        rig.Screen.ActiveTrack = 1;

        Assert.Equal(Upper, rig.Sync.StaffIndex);
        Assert.Equal(4, rig.RollPitches().Count);
        Assert.DoesNotContain(rig.Sync.OtherTracks.Models, model => model.TrackIndex == 1);
    }

    [Fact]
    public void ADragInTheLowerStaff_ChangesOnlyThatStaff_AndOneUndoGivesTheSongBack()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        GoLower(rig.Screen);
        var before = Content(rig);

        rig.Draw(Quarter + Inside, 48, toPitch: LowD);

        Assert.Equal("- 50 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void AMenuToolOfTheRoll_ChangesTheLowerStaff_AndOneUndoGivesTheSongBack()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());
        GoLower(rig.Screen);
        var before = Content(rig);
        rig.Screen.Selection.SelectNote(BeatAt(rig.Screen, Lower, 0, 1).Notes[0]);
        var tool = EditorTools.Registry.ForId("set-pitch")!;

        var result = tool.Run(rig.Screen, ToolValues.Defaults(tool.Fields).With("pitch", "D3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("- 50 - 43", Notes(rig.Screen, Lower, 0));
        Assert.Equal("72 - 64 -", Notes(rig.Screen, Upper, 0));
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void AGuitarToolOfTheRoll_WorksOnTheStaffOfTheCursor_AndOneUndoGivesTheSongBack()
    {
        using var rig = new PianoRollTwoStaffRig(OpenSong(TwoStaffGuitar));
        GoLower(rig.Screen);
        var before = Content(rig);
        rig.Screen.Selection.SelectNote(BeatAt(rig.Screen, Lower, 0, 0).Notes[0]);
        var tool = EditorTools.Registry.ForId("set-fret")!;

        var result = tool.Run(rig.Screen, ToolValues.Defaults(tool.Fields).With("fret", "7"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(7, (int)BeatAt(rig.Screen, Lower, 0, 0).Notes[0].Fret);
        Assert.Equal(5, (int)BeatAt(rig.Screen, Upper, 0, 0).Notes[0].Fret);
        rig.AssertUndoGivesBack(before);
    }

    [Fact]
    public void AClickOnTheRuler_PutsThePlayPlaceInTheEditedStaff()
    {
        using var rig = new PianoRollTwoStaffRig(OpenPiano());

        var position = RollPlayLine.BeatAt(rig.Screen.Score, rig.Sync.Model!.Time, 0, Quarter, Lower);

        Assert.Equal(new BeatPosition(0, Lower, 0, 0, 1), position);
    }
}
