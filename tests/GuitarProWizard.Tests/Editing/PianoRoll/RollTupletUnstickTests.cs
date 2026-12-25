using AlphaTab.Model;
using GuitarProWizard.Core.Building;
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

    // A quarter tied into a triplet, a triplet tied out into a quarter, and a quarter held under a triplet; the last quarter of bar 1 and the first of bar 2 are free to edit.
    private const string TieInto = ":4 0.5 :8 -.5 {tu 3} 3.5 {tu 3} 5.5 {tu 3} :4 7.5 8.5 | 3.5 5.5 7.5 8.5";
    private const string TieOut = ":4 0.5 :8 3.5 {tu 3} 5.5 {tu 3} 7.5 {tu 3} :4 -.5 8.5 | 3.5 5.5 7.5 8.5";
    private const string HeldUnder = ":4 0.5 :8 (2.4 3.5) {tu 3} (-.4 5.5) {tu 3} (-.4 7.5) {tu 3} :4 0.5 8.5 | 3.5 5.5 7.5 8.5";

    [Theory]
    [InlineData(TieInto, 2880, 53)]
    [InlineData(TieInto, 3840, 48)]
    [InlineData(TieOut, 2880, 53)]
    [InlineData(TieOut, 3840, 48)]
    [InlineData(HeldUnder, 2880, 53)]
    [InlineData(HeldUnder, 3840, 48)]
    public void APitchEditElsewhere_LeavesATripletWithATieOrAHeldNote_AsItWas(string bars, long editedStart, int pitch)
    {
        var screen = Screen(bars);
        var rig = new Rig(screen, StraightEighth, default);
        var before = WrittenBeats(screen.Score);

        rig.Apply(rig.Drag(rig.X(editedStart) + 8, rig.Y(pitch), rig.X(editedStart) + 8, rig.Y(pitch + 1)));

        var after = WrittenBeats(screen.Score);
        Assert.Equal(before.Count, after.Count);
        var changed = Assert.Single(Enumerable.Range(0, before.Count), index => before[index] != after[index]);
        // Only the fret of the edited note differs: one semitone up on the same string.
        Assert.Equal(RaisedByOneFret(before[changed]), after[changed]);

        screen.Undo();
        Assert.Equal(before, WrittenBeats(screen.Score));
    }

    // ----- A note made longer or moved over the start of a group ends where the group's first note starts (R18-X08-001) -----

    // A quarter (C3) before a triplet of eighths on beat 2.
    private const string QuarterThenTriplet = ":4 3.5 :8 5.5 {tu 3} 7.5 {tu 3} 8.5 {tu 3} :2 r";
    private const int Sixteenth = 240;
    private const int LowC = 48;

    [Theory]
    [InlineData(QuarterThenTriplet, Sixteenth, 960)]
    [InlineData(QuarterThenTriplet, StraightEighth, 960)]
    [InlineData(":4 (3.5 3.4) :8 5.5 {tu 3} 7.5 {tu 3} 8.5 {tu 3} :2 r", Sixteenth, 960)]
    [InlineData(":4 3.5 :16 5.5 {tu 5} 7.5 {tu 5} 8.5 {tu 5} 7.5 {tu 5} 5.5 {tu 5} :2 r", Sixteenth, 960)]
    [InlineData("\\ts 3 4 :4 3.5 :8 5.5 {tu 3} 7.5 {tu 3} 8.5 {tu 3} :4 r", Sixteenth, 960)]
    // A note, another note, then a group that begins with a rest: the first one is dragged far over both.
    [InlineData(":8 3.5 5.5 r {tu 3} 7.5 {tu 3} 8.5 {tu 3} :2 r", Sixteenth, 480)]
    // Tied into the first place of the group, and made one step longer.
    [InlineData(":4 3.5 :8 -.5 {tu 3} 7.5 {tu 3} 8.5 {tu 3} :2 r", Sixteenth, 1280)]
    public void ANoteDraggedLongerOverTheStartOfAGroup_LeavesTheSongAsItWas(string bars, int step, long end)
    {
        var screen = Screen(bars);
        var rig = new Rig(screen, step, default);
        string before = Describe(screen.Score);

        rig.Apply(rig.DragEnd(end, LowC, end + (end == 480 ? 720 : step)));

        Assert.Equal(before, Describe(screen.Score));
        AssertNoTimingOffsets(screen.Score);
    }

    [Theory]
    [InlineData("drag")]
    [InlineData("arrow key")]
    public void ANoteMovedOneStepIntoAGroup_EndsAtTheGroup(string way)
    {
        var screen = Screen(QuarterThenTriplet);
        var rig = new Rig(screen, Sixteenth, default);
        var saved = EditTestHelper.SavedContent(screen.Score);
        var item = rig.Model.NotesInBar(0).Single(note => note.Start == 0).Item;

        if (way == "drag")
        {
            rig.Apply(rig.DragNote(0, LowC, Sixteenth));
        }
        else
        {
            var context = new RollKeyContext(0, 0, 0, false, Sixteenth, default);
            Assert.True(screen.Apply(RollKeyEdits.MoveInTime(rig.Model, [item], context, 1, byBeat: false).Command!).Success);
        }

        Assert.Equal(["240+720", "960+320", "1280+320", "1600+320"], NotesRead(screen.Score));
        Assert.EndsWith("960+320:Eighth:50[3:2] 1280+320:Eighth:52[3:2] 1600+320:Eighth:53[3:2] 1920+1920:Half:r", Describe(screen.Score));
        AssertNoTimingOffsets(screen.Score);
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ANoteStretchedByTheSelectionBox_EndsAtTheGroup()
    {
        var screen = Screen(QuarterThenTriplet);
        var model = RollModel.Build(screen.Score, 0, 0);
        var item = model.NotesInBar(0).Single(note => note.Start == 0).Item;
        string before = Describe(screen.Score);
        var command = RollOperations.StretchBox(screen.Score, model, [item], new RollNoteBox(0, 1200, LowC, LowC)).Command!;

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.Equal(before, Describe(screen.Score));
        AssertNoTimingOffsets(screen.Score);
    }

    [Fact]
    public void AHalfNotePastedABeatBeforeAGroup_EndsAtTheGroup()
    {
        var screen = Screen(":4 r r :8 5.5 {tu 3} 7.5 {tu 3} 8.5 {tu 3} :4 r | :2 3.5 r");
        var model = RollModel.Build(screen.Score, 0, 0);
        var copied = RollOperations.Copy(screen.Score, model, [model.NotesInBar(1).Single().Item]);
        var command = RollOperations.PasteAt(model, copied, 960, stepTicks: Sixteenth).Command!;

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
        Assert.True(command.Apply(screen.Score).Success);

        Assert.Equal(
            "0+960:Quarter:r 960+960:Quarter:48 1920+320:Eighth:50[3:2] 2240+320:Eighth:52[3:2] 2560+320:Eighth:53[3:2] 2880+960:Quarter:r",
            Describe(screen.Score));
        AssertNoTimingOffsets(screen.Score);
    }

    [Fact]
    public void ANoteDraggedBesideTheSecondNoteOfAGroup_StillTakesTheGroupApart()
    {
        var screen = Screen(QuarterThenTriplet);
        var rig = new Rig(screen, Sixteenth, default);

        rig.Apply(rig.DragNote(0, LowC, 1200));

        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.False(IsTuplet(beat)));
    }

    private static void AssertNoTimingOffsets(Score score) =>
        Assert.All(ScoreFacts.AllNotes(score), note => Assert.Equal(0, NotePerformances.Get(note)?.OffsetTicks ?? 0));

    /// <summary>One text per beat of the song: bar, start, length, value, dots, tuplet, and each note's string, fret and ties.</summary>
    private static List<string> WrittenBeats(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat =>
            $"{beat.Voice.Bar.Index}:{beat.DisplayStart}+{beat.DisplayDuration} {beat.Duration} {beat.Dots} {beat.TupletNumerator}:{beat.TupletDenominator} "
            + string.Join(",", beat.Notes.OrderBy(note => note.String).Select(note => $"s{note.String} f{note.Fret} {(note.IsTieDestination ? "tiedIn" : "-")} {(note.TieDestination is null ? "-" : "tiedOut")}")))];

    private static string RaisedByOneFret(string beat) =>
        System.Text.RegularExpressions.Regex.Replace(beat, @" f(\d+) ", match => $" f{int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) + 1} ");
}
