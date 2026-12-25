using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-ISS-ROLL-TUPLET-GRID: the roll's grid is a note value with any tuplet (n in the time of m); drawing, snapping and the score follow it.</summary>
public class RollTupletGridTests
{
    private const int GesturePitch = 60;

    private static RollTimeMap TimeOfOneBar() => RollTimeMap.From(TestSongs.FromAlphaTex("\\title \"T\" . :1 r |"));

    // ----- The grid -----

    [Theory]
    [InlineData("1/8 3:2", new long[] { 0, 320, 640, 960, 1280 })]
    [InlineData("1/16 5:4", new long[] { 0, 192, 384, 576, 768, 960 })]
    [InlineData("1/16 6:4", new long[] { 0, 160, 320, 480, 640, 800, 960 })]
    [InlineData("1/16 7:4", new long[] { 0, 137, 274, 411, 549, 686, 823, 960, 1097 })]
    [InlineData("1/16 9:8", new long[] { 0, 213, 427, 640, 853, 1067, 1280, 1493, 1707, 1920 })]
    [InlineData("1/4 5:4", new long[] { 0, 768, 1536, 2304, 3072 })]
    public void GridLines_OfANoteValueAndATuplet_AreTheEvenPlacesOfTheTuplet(string name, long[] expected)
    {
        var step = RollChoices.GridStepNamed(name);

        var lines = TimeOfOneBar().GridSteps(0, step.ExactTicks).Take(expected.Length).ToList();

        Assert.Equal(expected, lines);
    }

    [Fact]
    public void GridLines_OfA74Grid_AddUpToTheBarWithoutDrift()
    {
        var step = RollChoices.GridStepNamed("1/16 7:4");

        var lines = TimeOfOneBar().GridSteps(0, step.ExactTicks).ToList();

        Assert.Equal(28, lines.Count);
        Assert.Equal(3703, lines[^1]);
        Assert.Equal(1920, lines[14]);
    }

    [Fact]
    public void GridStep_OfANoteValueAndATuplet_IsTheValueTimesTheTimeOverTheNotes()
    {
        var step = RollChoices.GridStepNamed("1/16 5:4");

        Assert.Equal(192, step.Ticks);
        Assert.Equal(240, step.ValueTicks);
        Assert.Equal(new GridTuplet(5, 4), step.Tuplet);
        Assert.Equal("1/16 5:4", step.Name);
    }

    [Fact]
    public void GridStep_OfATripletNameAndOfTheTypedThreeInTwo_IsTheSameListedStep()
    {
        Assert.Equal(RollChoices.GridStepNamed("1/8 triplet"), RollChoices.GridStepNamed("1/8 3:2"));
        Assert.Equal(320, RollChoices.GridStepNamed("1/8 3:2").Ticks);
        Assert.True(RollChoices.GridStepNamed("1/8 triplet").IsTriplet);
    }

    [Fact]
    public void WithTuplet_OfADottedValue_TakesThePlainValueOfTheSameName()
    {
        var dotted = RollChoices.GridStepNamed("1/8 dotted");

        var step = RollGrid.WithTuplet(dotted, new GridTuplet(5, 4));

        Assert.Equal("1/8 5:4", step.Name);
        Assert.Equal(384, step.Ticks);
        Assert.Same(dotted, RollGrid.WithTuplet(dotted, default));
    }

    [Fact]
    public void WithTuplet_OfADuplet_DrawsTwoEqualNotesInTheTimeOfThreeEighths()
    {
        var step = RollGrid.WithTuplet(RollChoices.GridStepNamed("1/8"), new GridTuplet(2, 3));

        Assert.Equal("1/8 2:3", step.Name);
        Assert.Equal(720, step.Ticks);
    }

    [Theory]
    [InlineData("1/8 dotted 5:4")]
    [InlineData("1/8 4:6")]
    [InlineData("1/8 x")]
    [InlineData("nonsense")]
    public void GridStepNamed_WithANameThatIsNoGridStep_GivesTheDefaultSixteenth(string name)
    {
        Assert.Equal("1/16", RollChoices.GridStepNamed(name).Name);
    }

    [Theory]
    [InlineData("9:8", true, 9, 8)]
    [InlineData(" 5 : 4 ", true, 5, 4)]
    [InlineData("13:2", true, 13, 2)]
    [InlineData("2:3", true, 2, 3)]
    [InlineData("4:6", false, 0, 0)]
    [InlineData("14:4", false, 0, 0)]
    [InlineData("5:4:3", false, 0, 0)]
    [InlineData("none", false, 0, 0)]
    [InlineData("", false, 0, 0)]
    [InlineData(null, false, 0, 0)]
    public void TryParse_OfTypedTuplets_TakesWholeNumbersThatAGuitarProFileKeeps(string? text, bool isTuplet, int notes, int inTimeOf)
    {
        Assert.Equal(isTuplet, GridTuplet.TryParse(text, out var tuplet));
        Assert.Equal(new GridTuplet(notes, inTimeOf), tuplet);
    }

    [Fact]
    public void Snap_OnA74Grid_GoesToTheNearestPlaceOfTheBar()
    {
        var time = TimeOfOneBar();
        double step = RollChoices.GridStepNamed("1/16 7:4").ExactTicks;

        Assert.Equal(411, RollGrid.Snap(time, 400, step));
        Assert.Equal(549, RollGrid.Snap(time, 530, step));
        Assert.Equal(960, RollGrid.Snap(time, 950, step));
        Assert.Equal(549, RollGrid.SnapDown(time, 560, step));
        Assert.Equal(1097, RollGrid.Snap(time, 1100, step));
    }

    // ----- Notes written as tuplets -----

    [Theory]
    [InlineData("1/8 3:2", 3, 2, Duration.Eighth)]
    [InlineData("1/16 5:4", 5, 4, Duration.Sixteenth)]
    [InlineData("1/16 6:4", 6, 4, Duration.Sixteenth)]
    [InlineData("1/16 7:4", 7, 4, Duration.Sixteenth)]
    [InlineData("1/16 9:8", 9, 8, Duration.Sixteenth)]
    [InlineData("1/8 5:4", 5, 4, Duration.Eighth)]
    public void NotesDrawnOnATupletGrid_AreWrittenAsThatTuplet_AndReadBackAfterAGuitarProSave(string gridName, int notes, int inTimeOf, Duration value)
    {
        var step = RollChoices.GridStepNamed(gridName);
        var screen = Screen(":1 r |");
        int groupLength = inTimeOf * step.ValueTicks;
        int placeLength = (int)Math.Round((double)groupLength / notes);
        var additions = Enumerable.Range(0, notes)
            .Select(place => NewNote(PlaceStart(0, groupLength, notes, place), placeLength))
            .ToList();

        var done = screen.Apply(Command(additions, step.Ticks, step.Tuplet));

        Assert.True(done.Success, done.Message);
        var written = NoteBeats(screen.Score);
        Assert.Equal(notes, written.Count);
        Assert.All(written, beat => Assert.Equal(notes, (int)beat.TupletNumerator));
        Assert.All(written, beat => Assert.Equal(inTimeOf, (int)beat.TupletDenominator));
        Assert.All(written, beat => Assert.Equal(value, beat.Duration));
        string expectedNotes = string.Join(" ", additions.Select(change => $"{change.Start}+{placeLength}"));
        Assert.Equal(expectedNotes, string.Join(" ", NotesRead(screen.Score)));

        var reopened = TestSongs.RoundTrip(screen.Score);

        Assert.Equal(Describe(screen.Score), Describe(reopened));
        Assert.Equal(expectedNotes, string.Join(" ", NotesRead(reopened)));
        Assert.All(NoteBeats(reopened), beat => Assert.Equal((notes, inTimeOf), ((int)beat.TupletNumerator, (int)beat.TupletDenominator)));
    }

    [Fact]
    public void NotesDrawnOnATupletGrid_UndoneAndDoneAgain_GiveTheSameBar()
    {
        var step = RollChoices.GridStepNamed("1/16 5:4");
        var screen = Screen(":1 r |");
        var additions = Enumerable.Range(0, 5).Select(place => NewNote(place * 192, 192)).ToList();
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, Command(additions, step.Ticks, step.Tuplet));

        screen.Apply(Command(additions, step.Ticks, step.Tuplet));
        string written = Describe(screen.Score);
        screen.Undo();
        screen.Redo();

        Assert.Equal(written, Describe(screen.Score));
    }

    // ----- Drawing with the pencil -----

    [Fact]
    public void Pencil_OnA74Grid_DrawsANoteOnAPlace_WrittenInASevenInFourGroupWithRests()
    {
        var step = RollChoices.GridStepNamed("1/16 7:4");
        var rig = new Rig(Screen(":1 r |"), step.Ticks, step.Tuplet);

        rig.Apply(rig.Click(430, GesturePitch));

        Assert.Equal(["411+137"], NotesRead(rig.Screen.Score));
        var beats = rig.Screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();
        var inGroup = beats.Where(IsTuplet).ToList();
        Assert.All(inGroup, beat => Assert.Equal((7, 4), ((int)beat.TupletNumerator, (int)beat.TupletDenominator)));
        // alphaTab cuts each beat of a 7:4 group to whole ticks, so the group is a tick or two short of its 960.
        Assert.InRange((int)Math.Round(inGroup.Sum(beat => beat.DisplayDuration)), 957, 960);
        Assert.Single(inGroup, beat => beat.Notes.Count > 0);
    }

    [Fact]
    public void Pencil_DraggedAcrossTwoPlacesOfAFiveInFourGrid_DrawsOneNoteOfWholePlaces()
    {
        var step = RollChoices.GridStepNamed("1/16 5:4");
        var rig = new Rig(Screen(":1 r |"), step.Ticks, step.Tuplet);

        rig.Apply(rig.Drag(rig.X(200), rig.Y(GesturePitch), rig.X(590), rig.Y(GesturePitch)));

        Assert.Equal(["192+384"], NotesRead(rig.Screen.Score));
        Assert.Equal(
            "0+192:Sixteenth:r[5:4] 192+384:Eighth:60[5:4] 576+384:Eighth:r[5:4] 960+960:Quarter:r 1920+1920:Half:r",
            Describe(rig.Screen.Score));
    }
}
