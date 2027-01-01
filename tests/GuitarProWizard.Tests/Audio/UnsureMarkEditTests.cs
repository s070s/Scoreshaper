using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Editing.PianoRoll;
using static GuitarProWizard.Tests.Audio.UnsureSongs;

namespace GuitarProWizard.Tests.Audio;

/// <summary>R1-U08-002: correcting an unsure note makes it sure, however it is corrected, and Undo brings the mark back.</summary>
public class UnsureMarkEditTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" \\instrument 25 :4 0.6 2.6 3.6 r | 5.6 5.6 5.6 5.6 |";
    private const string PianoSong = "\\title \"T\" . \\track \"K\" \\instrument 0 :4 c4 d4 e4 f4 |";
    private const string RollSong = "\\title \"T\" . \\track \"G\" \\instrument 25 :4 0.6 2.6 3.6 r | r r r r |";
    private const int E2 = 40;
    private const int Fs2 = 42;
    private const int G2 = 43;
    private const int A2 = 45;
    private const int C4 = 60;
    private const int D4 = 62;
    private const int G4 = 67;
    private const int Quarter = 960;
    private const int Inside = 480;

    /// <summary>The song with its first and third note unsure.</summary>
    private static EditorScreen OpenTwo(string alphaTex = Song)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        return Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 2));
    }

    private static BeatPosition Place(int bar, int beat) => new(0, 0, bar, 0, beat);

    private static void PutCursorOn(EditorScreen screen, int bar, int beat)
    {
        var note = NoteAt(screen.Score, bar, beat);
        screen.Cursor.MoveTo(note.Beat, StaffKind.Tab, (int)note.String, null);
    }

    /// <summary>The change takes one mark off; Undo gives the list and the song back; Redo takes it off again.</summary>
    private static void AssertMakesOneSure(EditorScreen screen, Func<EditResult> change)
    {
        var before = Marks(screen);
        var song = EditTestHelper.SavedContent(screen.Score);

        var result = change();

        Assert.True(result.Success, result.Message);
        Assert.Equal(before.Count - 1, Marks(screen).Count);
        Marked(screen);
        int steps = screen.History.UndoSteps;
        for (int step = 0; step < steps; step++)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(before, Marks(screen));
        Assert.Equal(song, EditTestHelper.SavedContent(screen.Score));
        for (int step = 0; step < steps; step++)
        {
            Assert.True(screen.Redo().Success);
        }

        Assert.Equal(before.Count - 1, Marks(screen).Count);
    }

    [Fact]
    public void TypedFret_WithOneDigit_MakesTheNoteSure()
    {
        using var screen = OpenTwo();
        PutCursorOn(screen, 0, 0);

        AssertMakesOneSure(screen, () => screen.Finish(screen.Entry.TypeFret(7)));
    }

    [Fact]
    public void TypedFret_WithTwoDigits_MakesTheNoteSure()
    {
        using var screen = OpenTwo();
        PutCursorOn(screen, 0, 0);

        AssertMakesOneSure(screen, () =>
        {
            screen.Finish(screen.Entry.TypeFret(1));
            return screen.Finish(screen.Entry.TypeFret(2));
        });
    }

    [Fact]
    public void TypedLength_MakesTheNoteSure()
    {
        using var screen = OpenTwo();
        PutCursorOn(screen, 0, 0);

        AssertMakesOneSure(screen, () => screen.Finish(screen.Entry.SetLength(Duration.Eighth)));
    }

    [Fact]
    public void AnotherString_MakesTheNoteSure()
    {
        using var screen = OpenTwo("\\title \"T\" . \\track \"G\" \\instrument 25 :4 5.6 2.6 3.6 r |");

        AssertMakesOneSure(screen, () => screen.Apply(Editing.PitchCommandTests.StringMove(screen.Score, Place(0, 0), 1, 2)));
    }

    [Fact]
    public void AnotherPianoPitch_MakesTheNoteSure()
    {
        // A piano note gets another pitch by a drag in the piano roll (a typed pitch only adds a note to the chord).
        using var rig = Roll(PianoSong, (0, 0), (0, 1));
        var song = EditTestHelper.SavedContent(rig.Screen.Score);
        var before = Marks(rig.Screen);

        rig.Draw(Inside, C4, Inside, G4);

        Assert.Equal([D4], MarkedPitches(rig));
        rig.AssertUndoGivesBack(song);
        Assert.Equal(before, Marks(rig.Screen));
    }

    [Theory]
    [InlineData(Song)]
    [InlineData(PianoSong)]
    public void DeleteKey_TakesTheNoteOffTheList(string alphaTex)
    {
        using var screen = OpenTwo(alphaTex);
        var note = NoteAt(screen.Score, 0, 0);
        screen.Cursor.MoveTo(note.Beat, note.IsStringed ? StaffKind.Tab : StaffKind.Standard, note.IsStringed ? (int)note.String : null, EditorCursor.SoundOf(note));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));

        AssertMakesOneSure(screen, () => keys.Do(EditorAction.Delete));
    }

    [Fact]
    public void AFretOneHigher_OfOneUnsureNote_MakesItSure()
    {
        using var screen = OpenTwo();
        var note = NoteAt(screen.Score, 0, 0);

        AssertMakesOneSure(screen, () => screen.Apply(new SetFretCommand(Place(0, 0), (int)note.String, (int)note.Fret + 1)));
    }

    [Fact]
    public void CancelledToolPreview_ChangesNothing()
    {
        using var screen = OpenTwo();
        var before = Marks(screen);
        var fret = new EditorTool("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
            (shown, _) => shown.Apply(new SetFretCommand(Place(0, 0), 1, 7)));
        var trial = new ToolTrial(screen, fret);

        Assert.True(trial.Try(ToolValues.Defaults(fret.Fields)).Success);
        Assert.Single(Marks(screen));
        trial.Cancel();

        Assert.Equal(before, Marks(screen));
    }

    [Fact]
    public void ARefusedChange_KeepsEveryMark()
    {
        using var screen = OpenTwo();
        var before = Marks(screen);

        var result = screen.Apply(new SetFretCommand(Place(0, 0), 9, 7));

        Assert.False(result.Success);
        Assert.Equal(before, Marks(screen));
    }

    [Fact]
    public void TripletTypedAtTheEnd_AndOneUndo_GivesTheFirstListBack()
    {
        using var screen = OpenTwo("\\title \"T\" . :4 0.6 2.6 3.6 5.6 |");
        var before = Marks(screen);
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();

        var result = toolbar.Triplet();

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Marks(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
    }

    [Fact]
    public void JoinedSteps_AreOneUndoWithTheListFromBeforeTheFirst()
    {
        using var screen = OpenTwo();
        var before = Marks(screen);
        screen.Apply(new SetFretCommand(Place(0, 0), 1, 7));
        screen.Apply(new SetFretCommand(Place(0, 2), 1, 7));

        screen.History.JoinLast(2);

        Assert.Empty(Marks(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, Marks(screen));
        Assert.True(screen.Redo().Success);
        Assert.Empty(Marks(screen));
    }

    [Fact]
    public void TwoStaves_KeepTheMarksOfTheNotesThatGoToTheSecondStaff()
    {
        var score = TestSongs.FromAlphaTex("\\title \"P\" . \\track \"K\" \\instrument 0 :4 c5 c3 e4 g2 |");
        using var screen = Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 1), NoteAt(score, 0, 3));
        var pitches = Marks(screen).Select(mark => mark.Pitch).ToList();

        var result = screen.Apply(new SetStavesCommand(0, true));

        Assert.True(result.Success, result.Message);
        var marked = Marked(screen);
        Assert.Equal(pitches, marked.Select(EditorCursor.SoundOf));
        Assert.Equal(1, (int)marked[1].Beat.Voice.Bar.Staff.Index);
    }

    private static PianoRollTwoStaffRig Roll(string alphaTex, params (int Bar, int Beat)[] unsure)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        var screen = Open(score, unsure.Select(place => NoteAt(score, place.Bar, place.Beat)).ToArray());
        return new PianoRollTwoStaffRig(screen);
    }

    private static List<int> MarkedPitches(PianoRollTwoStaffRig rig) => [.. Marked(rig.Screen).Select(EditorCursor.SoundOf)];

    [Theory]
    [InlineData(2 * Quarter, A2)]
    [InlineData(3 * Quarter, G2)]
    public void RollDragOfTheSureNote_LeavesTheOthersUnsure(int toTick, int toPitch)
    {
        using var rig = Roll(RollSong, (0, 0), (0, 1));
        var song = EditTestHelper.SavedContent(rig.Screen.Score);
        var before = Marks(rig.Screen);

        rig.Draw((2 * Quarter) + Inside, G2, toTick + Inside, toPitch);

        Assert.NotEqual(song, EditTestHelper.SavedContent(rig.Screen.Score));
        Assert.Equal([E2, Fs2], MarkedPitches(rig));
        rig.AssertUndoGivesBack(song);
        Assert.Equal(before, Marks(rig.Screen));
    }

    [Fact]
    public void AnotherStringForTheSureNote_LeavesTheOthersUnsure()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 5.6 r |");
        using var screen = Open(score, NoteAt(score, 0, 0), NoteAt(score, 0, 1));

        Assert.True(screen.Apply(Editing.PitchCommandTests.StringMove(screen.Score, Place(0, 2), 1, 2)).Success);

        Assert.Equal([E2, Fs2], Marked(screen).Select(EditorCursor.SoundOf));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3 * Quarter)]
    public void RollDragOfAnUnsureNote_LeavesOne(int toTick)
    {
        using var rig = Roll(RollSong, (0, 0), (0, 1));

        rig.Draw(Inside, E2, toTick + Inside, A2);

        Assert.Equal([Fs2], MarkedPitches(rig));
    }

    [Fact]
    public void NoteDrawnIntoTheEndOfAnUnsureOne_LeavesBothUnsure()
    {
        using var rig = Roll("\\title \"T\" . \\track \"G\" \\instrument 25 0.6.2 2.6.4 r.4 |", (0, 0), (0, 1));
        var held = Marked(rig.Screen)[0].Beat.DisplayDuration;

        rig.Draw(Quarter, A2);

        Assert.Equal([E2, Fs2], MarkedPitches(rig));
        Assert.True(Marked(rig.Screen)[0].Beat.DisplayDuration < held);
    }

    [Fact]
    public void NoteDrawnIntoAnUnsureNoteHeldOverTheBarLine_LeavesItUnsure()
    {
        using var rig = Roll("\\title \"T\" . \\track \"G\" \\instrument 25 :4 r r r 0.6 | -.6 r r r |", (0, 3));
        var song = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Draw(4 * Quarter, A2);

        Assert.NotEqual(song, EditTestHelper.SavedContent(rig.Screen.Score));
        Assert.Equal([E2], MarkedPitches(rig));
    }
}
