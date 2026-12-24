using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A whole triplet moved or copied by whole beats stays that triplet; else each of its notes lands on the grid.</summary>
public class RollTupletMoveTests
{
    private const int EighthTriplet = 320;
    private const int Sixteenth = 240;
    private const int Pitch = 60;
    private const string TripletOnBeatTwo = "0+960:Quarter:r 960+320:Eighth:60[3:2] 1280+320:Eighth:60[3:2] 1600+320:Eighth:60[3:2] 1920+1920:Half:r";

    /// <summary>A bar with a whole eighth triplet on beat 1, the straight 1/16 grid chosen and all three notes selected.</summary>
    private static Rig SelectedTriplet()
    {
        var screen = Screen(":1 r | r |");
        var done = screen.Apply(Command([.. new long[] { 0, 320, 640 }.Select(start => NewNote(start, EighthTriplet, Pitch))], EighthTriplet, GridTuplet.Triplet));
        Assert.True(done.Success, done.Message);
        var rig = new Rig(screen, Sixteenth, default);
        rig.Gestures.Selection = AllItems(screen).ToHashSet();
        return rig;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(320)]
    public void AWholeTripletDraggedByABeat_StaysATriplet(long grabbed)
    {
        var rig = SelectedTriplet();

        rig.Apply(rig.DragNote(grabbed, Pitch, 960));

        Assert.Equal(TripletOnBeatTwo, Describe(rig.Screen.Score));
        rig.Screen.Undo();
        Assert.Equal(["0+320", "320+320", "640+320"], NotesRead(rig.Screen.Score));
    }

    [Fact]
    public void AWholeTripletCopiedByDragging_IsATripletInBothPlaces()
    {
        var rig = SelectedTriplet();
        double fromX = rig.X(0) + 8;
        double toX = fromX + (960 * rig.View.PixelsPerTick);
        rig.Gestures.Press(fromX, rig.Y(Pitch), RollButton.Left, RollModifiers.Shift, 1);
        rig.Gestures.Move(toX, rig.Y(Pitch), RollModifiers.Shift);
        rig.Gestures.Release(toX, rig.Y(Pitch));

        rig.Apply(rig.Gestures.Finished);

        Assert.Equal(
            "0+320:Eighth:60[3:2] 320+320:Eighth:60[3:2] 640+320:Eighth:60[3:2] 960+320:Eighth:60[3:2] 1280+320:Eighth:60[3:2] 1600+320:Eighth:60[3:2] 1920+1920:Half:r",
            Describe(rig.Screen.Score));
    }

    [Fact]
    public void AWholeTripletMovedByABeatWithTheKeys_StaysATriplet()
    {
        var rig = SelectedTriplet();

        ApplyAndCheckUndo(rig.Screen, RollKeyEdits.MoveInTime(ModelOf(rig.Screen), AllItems(rig.Screen), Keys, 1, byBeat: true).Command);

        Assert.Equal(TripletOnBeatTwo, Describe(rig.Screen.Score));
    }

    [Fact]
    public void AWholeTripletDuplicatedAfter_IsCopiedAsATriplet()
    {
        var rig = SelectedTriplet();
        Assert.True(rig.Screen.Apply(RollKeyEdits.MoveInTime(ModelOf(rig.Screen), AllItems(rig.Screen), Keys, 1, byBeat: true).Command!).Success);

        ApplyAndCheckUndo(rig.Screen, RollOperations.DuplicateAfter(rig.Screen.Score, ModelOf(rig.Screen), AllItems(rig.Screen), Sixteenth).Command);

        Assert.Equal(
            "0+960:Quarter:r 960+320:Eighth:60[3:2] 1280+320:Eighth:60[3:2] 1600+320:Eighth:60[3:2] 1920+320:Eighth:60[3:2] 2240+320:Eighth:60[3:2] 2560+320:Eighth:60[3:2] 2880+960:Quarter:r",
            Describe(rig.Screen.Score));
    }

    [Fact]
    public void AWholeTripletMovedByASixteenth_LandsOnTheGrid()
    {
        var rig = SelectedTriplet();

        ApplyAndCheckUndo(rig.Screen, RollKeyEdits.MoveInTime(ModelOf(rig.Screen), AllItems(rig.Screen), Keys, 1, byBeat: false).Command);

        Assert.Equal(["240+240", "480+240", "960+240"], NotesRead(rig.Screen.Score));
    }
}
