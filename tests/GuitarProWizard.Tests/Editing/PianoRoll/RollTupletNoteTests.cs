using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-ISS-ROLL-TUPLET-NOTE: one note can have a tuplet length alone; the score writes it inside a tuplet group whose other places are rests.</summary>
public class RollTupletNoteTests
{
    private const int EighthTriplet = 320;
    private const int GesturePitch = 60;

    /// <summary>A screen with an empty bar that one note was written to, placed on a grid.</summary>
    private static EditorScreen Written(long start, int ticks, int gridStepTicks, GridTuplet tuplet)
    {
        var screen = Screen(":1 r |");
        var done = screen.Apply(Command([NewNote(start, ticks)], gridStepTicks, tuplet));
        Assert.True(done.Success, done.Message);
        return screen;
    }

    [Fact]
    public void OneTripletEighthAlone_OnTheFirstPlace_IsATripletGroupWithRestsInTheOtherPlaces()
    {
        var written = Written(0, EighthTriplet, EighthTriplet, GridTuplet.Triplet);

        Assert.Equal("0+320:Eighth:45[3:2] 320+640:Quarter:r[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(written.Score));
        Assert.Equal(["0+320"], NotesRead(written.Score));
    }

    [Fact]
    public void OneTripletEighthAlone_OnTheLastPlace_HasRestsBeforeIt()
    {
        var written = Written(2 * EighthTriplet, EighthTriplet, EighthTriplet, GridTuplet.Triplet);

        Assert.Equal("0+640:Quarter:r[3:2] 640+320:Eighth:45[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(written.Score));
    }

    [Fact]
    public void OneNoteOfTwoTripletPlaces_IsAQuarterInTheGroupWithARestAfterIt()
    {
        var written = Written(0, 2 * EighthTriplet, EighthTriplet, GridTuplet.Triplet);

        Assert.Equal("0+640:Quarter:45[3:2] 640+320:Eighth:r[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(written.Score));
        Assert.Equal(["0+640"], NotesRead(written.Score));
    }

    [Fact]
    public void OneFiveInFourSixteenthAlone_IsAGroupOfFiveWithRests()
    {
        var written = Written(0, 192, 192, new GridTuplet(5, 4));

        Assert.Equal("0+192:Sixteenth:45[5:4] 192+768:Quarter:r[5:4] 960+960:Quarter:r 1920+1920:Half:r", Describe(written.Score));
        Assert.Equal(["0+192"], NotesRead(written.Score));
    }

    [Fact]
    public void OneSingleTupletNote_SavedAsGuitarProAndOpenedAgain_KeepsItsGroup()
    {
        var written = Written(EighthTriplet, EighthTriplet, EighthTriplet, GridTuplet.Triplet);

        var reopened = TestSongs.RoundTrip(written.Score);

        Assert.Equal(Describe(written.Score), Describe(reopened));
        Assert.Equal(["320+320"], NotesRead(reopened));
    }

    [Fact]
    public void AStraightEighthOnATripletGrid_StaysAPlainNote()
    {
        var written = Written(0, 480, EighthTriplet, GridTuplet.Triplet);

        Assert.Equal("0+480:Eighth:45 480+480:Eighth:r 960+960:Quarter:r 1920+1920:Half:r", Describe(written.Score));
    }

    [Fact]
    public void OneTupletNote_UndoneAndDoneAgain_GivesTheSameBar()
    {
        var written = Written(EighthTriplet, EighthTriplet, EighthTriplet, GridTuplet.Triplet);
        string bar = Describe(written.Score);

        written.Undo();
        Assert.Equal("0+3840:Whole:r", Describe(written.Score));
        written.Redo();

        Assert.Equal(bar, Describe(written.Score));
    }

    // ----- Drawing and resizing with the pencil -----

    [Fact]
    public void Pencil_OnATripletGrid_DrawsOneNoteOfATripletLength()
    {
        var rig = new Rig(Screen(":1 r |"), EighthTriplet, GridTuplet.Triplet);

        rig.Apply(rig.Click(330, GesturePitch));

        Assert.Equal(["320+320"], NotesRead(rig.Screen.Score));
        Assert.Equal("0+320:Eighth:r[3:2] 320+320:Eighth:60[3:2] 640+320:Eighth:r[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(rig.Screen.Score));
    }

    [Fact]
    public void Pencil_ResizingTheTripletNoteToTwoPlaces_WritesItAsAQuarterInTheGroup()
    {
        var rig = new Rig(Screen(":1 r |"), EighthTriplet, GridTuplet.Triplet);
        rig.Apply(rig.Click(330, GesturePitch));

        rig.Apply(rig.DragEnd(2 * EighthTriplet, GesturePitch, 3 * EighthTriplet));

        Assert.Equal(["320+640"], NotesRead(rig.Screen.Score));
        Assert.Equal("0+320:Eighth:r[3:2] 320+640:Quarter:60[3:2] 960+960:Quarter:r 1920+1920:Half:r", Describe(rig.Screen.Score));
    }
}
