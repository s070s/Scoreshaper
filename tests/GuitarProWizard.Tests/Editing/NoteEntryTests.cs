using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class NoteEntryTests
{
    private const string TwoEmptyBars = "\\title \"T\" . :4 r.1 | r.1 |";
    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :4 5.6 5.6 5.6 5.6 |";
    private static readonly TimeSpan TwoDigitPause = NoteEntry.TwoDigitWindow * 2;
    private const int LowA = 45;
    private const int LowestStringLabel = 6;

    /// <summary>A clock the tests move by hand, so the two-digit window needs no waiting.</summary>
    private sealed class HandClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public void Pass(TimeSpan time) => now += time;

        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed record Setup(Score Score, EditHistory History, EditorCursor Cursor, NoteEntry Entry, HandClock Clock);

    private static Setup Start(string song, StaffKind kind = StaffKind.Tab, int bar = 0, int beat = 0, int pitch = LowA)
    {
        var score = TestSongs.FromAlphaTex(song);
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, kind, bar, beat, LowestString, pitch);
        var clock = new HandClock();
        return new Setup(score, history, cursor, new NoteEntry(score, history, cursor, clock), clock);
    }

    /// <summary>Saves, reopens and compares with the expected song; the no-op command only gives the helper something to apply.</summary>
    private static void AssertSaved(Score score, string expected) =>
        EditTestHelper.AssertSavedAs(score, new TestEditCommand(0, 0, 0, _ => { }, "check"), expected);

    private static List<(double String, double Fret)> NotesOfBeat(Score score, int bar, int beat) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.Select(note => (note.String, note.Fret)).ToList();

    [Fact]
    public void TypeFret_PutsTheNoteOnTheCursorsStringAndMovesOn()
    {
        var start = Start(TwoEmptyBars);

        Assert.True(start.Entry.TypeFret(5).Success);

        AssertSaved(start.Score, Song("5.6 r.2 r.4 | r.1 |"));
        Assert.Equal((0, 1), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal("Undo Set fret 5 on string 6", start.History.UndoText);
    }

    [Fact]
    public void TypeFret_ASecondDigitInTimeMakesATwoDigitFretInOneStep()
    {
        var start = Start(TwoEmptyBars);

        start.Entry.TypeFret(1);
        start.Clock.Pass(TimeSpan.FromMilliseconds(600));
        Assert.True(start.Entry.TypeFret(2).Success);

        AssertSaved(start.Score, Song("12.6 r.2 r.4 | r.1 |"));
        Assert.Equal((1, 0, 1), (start.History.UndoSteps, start.Cursor.Bar, start.Cursor.Beat));
        start.History.Undo();
        Assert.Empty(NotesOfBeat(start.Score, 0, 0));
    }

    [Fact]
    public void TypeFret_ALateSecondDigitOrOneTheStringLacksIsANewNote()
    {
        var late = Start(Song("r.1 |"));
        late.Entry.TypeFret(1);
        late.Clock.Pass(TimeSpan.FromMilliseconds(1100));
        late.Entry.TypeFret(2);
        Assert.Equal([(1d, 1d)], NotesOfBeat(late.Score, 0, 0));
        Assert.Equal([(1d, 2d)], NotesOfBeat(late.Score, 0, 1));

        var tooHigh = Start(Song("r.1 |"));
        tooHigh.Entry.TypeFret(3);
        tooHigh.Entry.TypeFret(0);
        Assert.Equal([(1d, 3d)], NotesOfBeat(tooHigh.Score, 0, 0));
        Assert.Equal([(1d, 0d)], NotesOfBeat(tooHigh.Score, 0, 1));
        Assert.Equal(2, tooHigh.History.UndoSteps);
    }

    [Fact]
    public void TabAndStaffGiveTheSameNote()
    {
        var tab = Start(TwoEmptyBars);
        tab.Entry.TypeFret(5);

        var staff = Start(TwoEmptyBars, StaffKind.Standard);
        staff.Entry.TypeString(LowestStringLabel);
        staff.Entry.TypeLetter('A');

        Assert.Equal(EditTestHelper.NoteFacts(tab.Score), EditTestHelper.NoteFacts(staff.Score));
        AssertSaved(staff.Score, Song("5.6 r.2 r.4 | r.1 |"));
    }

    [Fact]
    public void TypeLetter_TakesTheNoteNearestTheNoteBeforeAndChoosesTheString()
    {
        var start = Start(TwoEmptyBars, StaffKind.Standard);

        start.Entry.TypeLetter('G');
        start.Entry.TypeLetter('C');

        var notes = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => note.RealValue).ToList();
        Assert.Equal([43d, 48d], notes);
        Assert.False(start.Entry.TypeLetter('H').Success);
        Assert.False(start.Entry.TypeString(7).Success);
    }

    [Fact]
    public void Length_FirstGivesTheNextNoteItAndPitchFirstChangesTheNote()
    {
        var first = Start(TwoEmptyBars);
        first.Entry.SetLength(Duration.Eighth);
        first.Entry.TypeFret(5);
        Assert.Equal(Duration.Eighth, first.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);

        var second = Start(TwoEmptyBars);
        second.Entry.TypeFret(5);
        second.Cursor.PreviousBeat();
        Assert.True(second.Entry.SetLength(Duration.Eighth).Success);
        AssertSaved(second.Score, Song("5.6.8 r.8 r.2 r.4 | r.1 |"));
    }

    [Fact]
    public void Length_ALongerNoteThanTheBarHasRoomForIsRefusedAndChangesNothing()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"));
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.SetLength(Duration.Half);

        Assert.Equal("Bar 1 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        Assert.Equal(0, start.History.UndoSteps);
    }

    [Fact]
    public void EnterRest_MakesARestOfTheCurrentLengthAndMovesOn()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"));

        Assert.True(start.Entry.EnterRest().Success);

        AssertSaved(start.Score, Song("r 2.6 3.6 0.6 |"));
        Assert.Equal(1, start.Cursor.Beat);
    }

    [Fact]
    public void Entry_ReplacesWhatTheBeatHeldAndTheNextBarIsNextWhenTheBarIsFull()
    {
        var start = Start("\\title \"T\" . :4 (0.6 2.5) 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |", bar: 0, beat: 0);
        start.Entry.TypeFret(7);
        Assert.Equal([(1d, 7d)], NotesOfBeat(start.Score, 0, 0));

        start.Cursor.NextBeat();
        start.Entry.TypeFret(1);
        Assert.Equal((0, 3), (start.Cursor.Bar, start.Cursor.Beat));
        start.Clock.Pass(TwoDigitPause);
        start.Entry.TypeFret(2);
        Assert.Equal((1, 0), (start.Cursor.Bar, start.Cursor.Beat));
    }

    [Fact]
    public void Entry_AtTheEndOfTheSongAddsABarInEveryTrackAndUndoesInOneStep()
    {
        var start = Start(TwoTracks, bar: 0, beat: 3);
        start.Entry.TypeFret(1);
        Assert.True(start.Cursor.IsAtEnd);
        start.Clock.Pass(TwoDigitPause);
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(2).Success);

        Assert.All(start.Score.Tracks, track => Assert.Equal(2, track.Staves[0].Bars.Count));
        Assert.Equal((1, 1), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal(2, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_ATwoDigitFretAtTheEndOfTheSongTakesBackTheAddedBar()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"), bar: 0, beat: 3);
        start.Entry.TypeFret(0);
        Assert.True(start.Cursor.IsAtEnd);

        start.Entry.TypeFret(1);
        start.Entry.TypeFret(2);

        Assert.Equal(2, start.Score.Tracks[0].Staves[0].Bars.Count);
        Assert.Equal([(1d, 12d)], NotesOfBeat(start.Score, 1, 0));
        Assert.Equal(2, start.History.UndoSteps);
    }

    [Fact]
    public void Insert_PushesTheRestOfTheBarOnAndAddsABarAtTheEndOfTheSong()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |"), bar: 0, beat: 1);
        start.Entry.IsInsertMode = true;
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("0.6 7.6 2.6 3.6 | 0.6 5.6 5.6 5.6 | 5.6 r.2 r.4 |"));
        Assert.Equal((0, 2), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        Assert.Equal(2, start.Score.Tracks[0].Staves[0].Bars.Count);
    }

    [Fact]
    public void Insert_ALongLengthCutsARestAtTheBarEndAndPushesOnThroughTheBars()
    {
        var start = Start(Song("r.1 | 0.6.4 0.6 0.6 0.6 |"));
        start.Entry.IsInsertMode = true;
        start.Entry.SetLength(Duration.Half);

        Assert.True(start.Entry.TypeFret(5).Success);

        AssertSaved(start.Score, Song("5.6.2 r.2 | r.2 0.6.4 0.6 | 0.6 0.6 r.2 |"));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void Insert_SilenceIsNotPushedIntoABarOfItsOwn()
    {
        var start = Start(Song("0.6 r r r | r.1 |"));
        start.Entry.IsInsertMode = true;

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("7.6 0.6 r r | r.1 |"));
    }

    [Fact]
    public void Insert_ATiedNoteIsRefusedAndChangesNothing()
    {
        var start = Start(Song("0.6 2.6 3.6 5.6 | -.6 2.6 3.6 0.6 |"));
        start.Entry.IsInsertMode = true;
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.TypeFret(7);

        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        Assert.Equal(0, start.History.UndoSteps);
    }

    [Fact]
    public void RhythmFirst_LengthsAddRestsAndPitchModeTurnsThemIntoNotesOfTheirOwnLength()
    {
        var start = Start(TwoEmptyBars);
        start.Entry.SetRhythmMode(true);
        start.Entry.SetLength(Duration.Eighth);
        start.Entry.SetLength(Duration.Quarter);
        start.Entry.SetLength(Duration.Eighth);
        Assert.False(start.Entry.TypeFret(5).Success);
        Assert.Equal(3, start.History.UndoSteps);

        start.Entry.SetRhythmMode(false);
        Assert.Equal((0, 0), (start.Cursor.Bar, start.Cursor.Beat));
        foreach (int fret in new[] { 1, 2, 3 })
        {
            start.Entry.TypeFret(fret);
            start.Clock.Pass(TwoDigitPause);
        }

        AssertSaved(start.Score, Song("1.6.8 2.6.4 3.6.8 r.4{d} r.8 | r.1 |"));
        Assert.Equal((0, 3), (start.Cursor.Bar, start.Cursor.Beat));
    }

    [Fact]
    public void FillBar_FillsAShortBarWithRestsOfTheLengthAndUndoRestoresTheBytes()
    {
        var start = Start(Song("0.6 2.6 | 5.6 5.6 5.6 5.6 |"));
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.FillBar().Success);

        AssertSaved(start.Score, Song("0.6 2.6 r r | 5.6 5.6 5.6 5.6 |"));
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void FillBar_UsesShorterRestsForTheRemainderAndRefusesAFullBar()
    {
        var start = Start(Song("0.6 2.6 r.8 | 5.6.4 5.6 5.6 5.6 |"), beat: 2);
        start.Entry.SetLength(Duration.Half);

        Assert.True(start.Entry.FillBar().Success);

        AssertSaved(start.Score, Song("0.6 2.6 r.8 r.4{d} | 5.6.4 5.6 5.6 5.6 |"));
        Assert.Equal("This bar is already full.", start.Entry.FillBar().Message);
    }
}
