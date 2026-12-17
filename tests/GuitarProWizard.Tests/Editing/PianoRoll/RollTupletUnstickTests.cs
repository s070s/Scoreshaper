using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-ISS-ROLL-TUPLET-UNSTICK: notes drawn on a tuplet grid follow the grid they are moved or resized on. The fault was in <c>VoiceLayout</c>: it refused every time
/// edit in a bar that had a tuplet beat ("so its notes cannot be moved or resized in time"), so a triplet note stayed where and what it was.
/// </summary>
public class RollTupletUnstickTests
{
    private const int EighthTriplet = 320;
    private const int StraightEighth = 480;
    private const int GesturePitch = 60;

    /// <summary>A bar with triplet-eighth notes at the starts, written on the triplet grid, and a gesture rig on the triplet grid.</summary>
    private static Rig RigWithTriplets(params long[] starts)
    {
        var screen = Screen(":1 r |");
        var done = screen.Apply(Command([.. starts.Select(start => NewNote(start, EighthTriplet, GesturePitch))], EighthTriplet, GridTuplet.Triplet));
        Assert.True(done.Success, done.Message);
        return new Rig(screen, EighthTriplet, GridTuplet.Triplet);
    }

    [Fact]
    public void ATripletNoteMovedOnAStraightGrid_BecomesStraight_AndTheOtherTripletsStayTriplets()
    {
        var rig = RigWithTriplets(0, 320, 640);
        rig.UseGrid(StraightEighth, default);

        rig.Apply(rig.DragNote(320, GesturePitch, 480));

        Assert.Equal(
            "0+320:Eighth:60[3:2] 320+320:Eighth:r[3:2] 640+320:Eighth:60[3:2] 960+480:Eighth:60 1440+480:Eighth:r 1920+1920:Half:r",
            Describe(rig.Screen.Score));
        Assert.Equal(["0+320", "640+320", "960+480"], NotesRead(rig.Screen.Score));
    }

    [Fact]
    public void ATripletNoteResizedOnAStraightGrid_BecomesStraight()
    {
        var rig = RigWithTriplets(960);
        rig.UseGrid(StraightEighth, default);

        rig.Apply(rig.DragEnd(960 + EighthTriplet, GesturePitch, 1440));

        Assert.Equal(["960+480"], NotesRead(rig.Screen.Score));
        Assert.Equal("0+960:Quarter:r 960+480:Eighth:60 1440+480:Eighth:r 1920+1920:Half:r", Describe(rig.Screen.Score));
        Assert.All(rig.Screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.False(IsTuplet(beat)));
    }

    [Fact]
    public void ATripletNoteMovedOnTheTripletGrid_StaysATriplet_InItsNewGroup()
    {
        var rig = RigWithTriplets(0, 320, 640);

        rig.Apply(rig.DragNote(320, GesturePitch, 640));

        Assert.Equal(
            "0+320:Eighth:60[3:2] 320+320:Eighth:r[3:2] 640+320:Eighth:60[3:2] 960+320:Eighth:60[3:2] 1280+640:Quarter:r[3:2] 1920+1920:Half:r",
            Describe(rig.Screen.Score));
    }

    [Fact]
    public void ATripletNoteMovedOnASevenInFourGrid_FollowsThatGrid()
    {
        var rig = RigWithTriplets(0, 320, 640);
        var sevenInFour = RollChoices.GridStepNamed("1/16 7:4");
        rig.UseGrid(sevenInFour.Ticks, sevenInFour.Tuplet);

        rig.Apply(rig.DragNote(320, GesturePitch, 640));

        var notesRead = NotesRead(rig.Screen.Score);
        Assert.Equal(["0+320", "640+320", "960+274"], notesRead);
        Assert.Contains("[7:4]", Describe(rig.Screen.Score));
    }

    [Fact]
    public void ChangingOnlyThePitchOfATripletNote_KeepsItsTuplet_WhateverTheGrid()
    {
        var rig = RigWithTriplets(0, 320, 640);
        rig.UseGrid(StraightEighth, default);

        rig.Apply(rig.Drag(rig.X(320) + 8, rig.Y(GesturePitch), rig.X(320) + 8, rig.Y(GesturePitch + 2)));

        Assert.Equal("0+320:Eighth:60[3:2] 320+320:Eighth:62[3:2] 640+320:Eighth:60[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(rig.Screen.Score));
    }

    [Fact]
    public void ATimeEditOfAPlainNote_InABarWithATuplet_LeavesTheTupletAsItWas()
    {
        var rig = RigWithTriplets(0, 320, 640);
        rig.UseGrid(StraightEighth, default);
        rig.Apply(rig.Click(1920, GesturePitch));

        rig.Apply(rig.DragNote(1920, GesturePitch, 960));

        Assert.Equal(
            "0+320:Eighth:60[3:2] 320+320:Eighth:60[3:2] 640+320:Eighth:60[3:2] 960+960:Quarter:r 1920+960:Quarter:r 2880+480:Eighth:60 3360+480:Eighth:r",
            Describe(rig.Screen.Score));
    }

    [Fact]
    public void ATupletMadeByTheEditor_CanBeMovedInTheRoll()
    {
        var screen = Screen(":8 3.5 {tu 3} 3.5 {tu 3} 3.5 {tu 3} :4 r r r | r |");
        var rig = new Rig(screen, StraightEighth, default);

        rig.Apply(rig.DragNote(640, 48, 1280));

        Assert.Equal(["0+320", "320+320", "1920+480"], NotesRead(screen.Score));
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();
        Assert.True(IsTuplet(beats[0]) && IsTuplet(beats[1]) && IsTuplet(beats[2]));
        Assert.Contains(beats, beat => !IsTuplet(beat) && beat.Notes.Count > 0);
    }

    [Fact]
    public void AMovedTripletNote_UndoneAndDoneAgain_GivesTheSameBars()
    {
        var rig = RigWithTriplets(0, 320, 640);
        string before = Describe(rig.Screen.Score);
        rig.UseGrid(StraightEighth, default);
        rig.Apply(rig.DragNote(320, GesturePitch, 480));
        string moved = Describe(rig.Screen.Score);

        rig.Screen.Undo();
        Assert.Equal(before, Describe(rig.Screen.Score));
        rig.Screen.Redo();

        Assert.Equal(moved, Describe(rig.Screen.Score));
    }

    [Fact]
    public void AMovedTripletNote_SavedAsGuitarProAndOpenedAgain_KeepsTheStraightNoteAndTheTriplets()
    {
        var rig = RigWithTriplets(0, 320, 640);
        rig.UseGrid(StraightEighth, default);
        rig.Apply(rig.DragNote(320, GesturePitch, 480));

        var reopened = TestSongs.RoundTrip(rig.Screen.Score);

        Assert.Equal(Describe(rig.Screen.Score), Describe(reopened));
        Assert.Equal(["0+320", "640+320", "960+480"], NotesRead(reopened));
    }
}
