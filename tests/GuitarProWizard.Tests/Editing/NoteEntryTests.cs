using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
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
        private long ticks;

        public void Pass(TimeSpan time)
        {
            now += time;
            ticks += time.Ticks;
        }

        /// <summary>Windows sets its clock back; the running time does not change.</summary>
        public void SetWallClockBack(TimeSpan time) => now -= time;

        public override DateTimeOffset GetUtcNow() => now;

        public override long GetTimestamp() => ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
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

    /// <summary>Chooses the length at the end of the song (no beat there to change), then puts the cursor back: only the next entry gets the length.</summary>
    private static void ChooseLengthAtTheEnd(Setup start, Duration length)
    {
        var beat = start.Cursor.CurrentBeat!;
        start.Cursor.LastItem();
        start.Cursor.NextBeat();
        Assert.True(start.Entry.SetLength(length).Success);
        start.Cursor.MoveTo(beat, start.Cursor.Kind, null, null);
    }

    private static List<(double String, double Fret)> NotesOfBeat(Score score, int bar, int beat) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.Select(note => (note.String, note.Fret)).ToList();

    [Theory]
    // Voice 2 has a low C (string 5, fret 3) before the cursor, voice 1 high notes later: the C typed goes next to the low one.
    [InlineData("0.6 0.6 0.6 0.6 | 12.1 12.1 12.1 12.1 | \\voice 3.5 r r r | r.1 |", 0, 1, 'C', 48)]
    // An empty voice 2 at the song's start has no note before it in either voice: the cursor's own line (a low A) counts.
    [InlineData("0.6 0.6 0.6 0.6 | 12.1 12.1 12.1 12.1 | \\voice r.1 | r.1 |", 0, 0, 'A', LowA)]
    // Voice 2 of bar 2 is empty: the note of voice 1 that sounds before the cursor counts, not the high ones after it.
    [InlineData("0.6 0.6 0.6 0.6 | 0.6 12.1 12.1 12.1 | \\voice r.1 | r.1 |", 1, 0, 'F', 41)]
    public void TypeLetter_InVoiceTwo_LooksForTheNoteBeforeTheCursor(string bars, int bar, int beat, char letter, int expected)
    {
        var start = Start("\\title \"T\" . :4 " + bars);
        start.Cursor.MoveTo(start.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0], StaffKind.Standard, null, LowA);
        Assert.True(start.Cursor.SetVoice(2).Success);
        for (int step = 0; step < beat; step++)
        {
            start.Cursor.NextBeat();
        }

        Assert.True(start.Entry.TypeLetter(letter).Success);

        Assert.Equal(expected, (int)start.Score.Tracks[0].Staves[0].Bars[bar].Voices[1].Beats[beat].Notes[0].RealValue);
    }

    [Fact]
    public void TypeLetter_FollowsTheKeyOfTheBar()
    {
        var start = Start("\\title \"T\" . \\ks B :4 r.1 | r.1 |", StaffKind.Standard, pitch: 60);
        start.Cursor.MoveTo(start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0], StaffKind.Standard, null, 60);

        foreach (char letter in "CDEFGAB")
        {
            Assert.True(start.Entry.TypeLetter(letter).Success);
        }

        Assert.Equal([61, 63, 64, 66, 68, 70, 71], start.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
    }

    [Fact]
    public void TypeFret_PutsTheNoteOnTheCursorsStringWithTheEntryLengthAndStaysOnTheBeat()
    {
        var start = Start(TwoEmptyBars);
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(5).Success);

        AssertSaved(start.Score, Song("5.6.4 r.2{d} | r.1 |"));
        Assert.Equal((0, 0), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal("Undo Set fret 5 on string 6", start.History.UndoText);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_TwoDigitsOnADeadNote_GiveASoundingNote()
    {
        var start = Start(Song("x.6 2.6 3.6 0.6 |"));

        Assert.True(start.Entry.TypeFret(1).Success);
        Assert.True(start.Entry.TypeFret(2).Success);

        var note = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((12.0, false), (note.Fret, note.IsDead));
    }

    [Fact]
    public void TypeFret_OnAGraceNote_ChangesOnlyItsPitch()
    {
        var start = Start(Song("0.6 3.6.8{gr} 2.6.4 3.6 5.6 |"), beat: 1);

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("0.6 7.6.8{gr} 2.6.4 3.6 5.6 |"));
    }

    [Fact]
    public void TypeFret_ADigitOnAnotherStringAddsToTheChordAndKeepsTheLength()
    {
        var start = Start(Song("0.6.2 2.6.4 3.6.4 |"));
        var before = EditTestHelper.SavedContent(start.Score);
        start.Cursor.StringUp();

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("(0.6 7.5).2 2.6.4 3.6.4 |"));
        Assert.Equal((0, 0), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_OverAHalfNoteKeepsTheHalfAndOverAnEighthAfterQuartersIsNotRefused()
    {
        var half = Start(Song("0.6.2 2.6.4 3.6.4 |"));
        Assert.True(half.Entry.TypeFret(7).Success);
        AssertSaved(half.Score, Song("7.6.2 2.6.4 3.6.4 |"));

        var eighth = Start(Song("0.6 2.6 3.6 0.6.8 0.6.8 |"), beat: 3);
        // The note gets longer and pushes the music on; undone, the length for the next typed note stays a half.
        Assert.True(eighth.Entry.SetLength(Duration.Half).Success);
        eighth.History.Undo();
        var before = EditTestHelper.SavedContent(eighth.Score);
        Assert.True(eighth.Entry.TypeFret(5).Success);
        AssertSaved(eighth.Score, Song("0.6 2.6 3.6 5.6.8 0.6.8 |"));
        eighth.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(eighth.Score));
    }

    [Fact]
    public void TypeFret_OnARestMakesANoteOfTheChosenLength_TheRestOfTheTimeStaysARest()
    {
        var start = Start(Song("0.6 r.2 0.6.4 |"), beat: 1);
        ChooseLengthAtTheEnd(start, Duration.Eighth);

        Assert.True(start.Entry.TypeFret(4).Success);

        AssertSaved(start.Score, Song("0.6.4 4.6.8 r.4{d} 0.6.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_OnARestShorterThanTheChosenLength_PushesTheMusicOn_InOneUndoStep()
    {
        var start = Start(Song("0.6 r.4{d} 0.6.8 0.6.4 |"), beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.TypeFret(4).Success);

        AssertSaved(start.Score, Song("0.6.4 4.6.2 0.6.8 0.6.8 | -.6.8 r.2{d} r.8 |"));
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeLetter_OnARestLongerThanTheChosenLength_MakesANoteOfTheChosenLength_TheRestOfTheTimeStaysARest()
    {
        var start = Start(Song("0.6 r.2 0.6.4 |"), StaffKind.Standard, beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Eighth);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.TypeLetter('A').Success);

        AssertSaved(start.Score, Song("0.6.4 5.6.8 r.4{d} 0.6.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_OnARestWithMoreChosenLengthThanTheBarHasLeft_FillsTheBarAndTiesIntoTheNextBar_InOneUndoStep()
    {
        var start = Start(Song("0.6 2.6 3.6 r | r r r r |"), beat: 3);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Whole);

        Assert.True(start.Entry.TypeFret(4).Success);

        AssertSaved(start.Score, Song("0.6 2.6 3.6 4.6 | -.6.2{d} r.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeLetter_OnARestWithMoreChosenLengthThanTheBarHasLeft_FillsTheBarAndTiesIntoTheNextBar_InOneUndoStep()
    {
        var start = Start(Song("0.6 2.6 3.6 r | r r r r |"), StaffKind.Standard, beat: 3);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Whole);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.TypeLetter('A').Success);

        AssertSaved(start.Score, Song("0.6 2.6 3.6 5.6 | -.6.2{d} r.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeLetter_OnAnExistingNote_KeepsTheNotesLengthWhateverIsChosen()
    {
        var start = Start(Song("0.6.2 2.6.4 3.6.4 |"), StaffKind.Standard);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Eighth);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.TypeLetter('B').Success);

        Assert.Equal(Duration.Half, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal(3, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeLetter_OnAnExistingDottedNote_KeepsItsLengthAndDot()
    {
        var start = Start(Song("0.6.4{d} 2.6.8 3.6.4 |"), StaffKind.Standard);
        ChooseLengthAtTheEnd(start, Duration.Sixteenth);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.TypeLetter('A').Success);

        AssertSaved(start.Score, Song("5.6.4{d} 2.6.8 3.6.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void EnterCursorPitch_OnARestLongerThanTheChosenLength_WritesTheCursorsNote_TheRestOfTheTimeStaysARest()
    {
        var start = Start(Song("0.6 r.2 0.6.4 |"), StaffKind.Standard, beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);
        ChooseLengthAtTheEnd(start, Duration.Eighth);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.EnterCursorPitch().Success);

        AssertSaved(start.Score, Song("0.6.4 5.6.8 r.4{d} 0.6.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
        Assert.Equal(2, start.Cursor.Beat);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void EnterCursorPitch_OnARestWithMoreChosenLengthThanTheBarHasLeft_FillsTheBarAndTiesIntoTheNextBar()
    {
        var start = Start(Song("0.6 2.6 3.6 r | r r r r |"), StaffKind.Standard, beat: 3);
        ChooseLengthAtTheEnd(start, Duration.Whole);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.EnterCursorPitch().Success);

        AssertSaved(start.Score, Song("0.6 2.6 3.6 5.6 | -.6.2{d} r.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void EnterCursorPitch_OnAnExistingNote_KeepsTheNotesLengthWhateverIsChosen()
    {
        var start = Start(Song("0.6.2 2.6.4 3.6.4 |"), StaffKind.Standard);
        ChooseLengthAtTheEnd(start, Duration.Eighth);

        Assert.True(start.Entry.EnterCursorPitch().Success);

        var first = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal(Duration.Half, first.Duration);
        Assert.Equal(LowA, (int)first.Notes.Single().RealValue);
        Assert.Equal(3, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
    }

    [Fact]
    public void EnterCursorPitch_InInsertMode_PushesTheLaterMusicOn_AndWritesTheCursorsNote()
    {
        var start = Start(Song("0.6 2.6 3.6 |"), StaffKind.Standard, beat: 1);
        start.Entry.IsInsertMode = true;

        Assert.True(start.Entry.EnterCursorPitch().Success);

        var beats = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(LowA, (int)beats[1].Notes.Single().RealValue);
        Assert.Equal(4, beats.Count);
    }

    [Fact]
    public void TypeFret_OnTheStaffWithChooseString_PutsTheFretOnTheStringNearestTheCursorsPitch()
    {
        var start = Start(Song("0.6 2.6 3.6 r |"), StaffKind.Standard, beat: 3);

        Assert.True(start.Entry.TypeFret(0, choosesString: true).Success);

        AssertSaved(start.Score, Song("0.6 2.6 3.6 0.5 |"));
    }

    [Fact]
    public void TypeFret_OnTheStaffWithChooseString_JoinsASecondQuickDigitIntoOneFret()
    {
        var start = Start(Song("0.6 2.6 3.6 r |"), StaffKind.Standard, beat: 3, pitch: 52);

        Assert.True(start.Entry.TypeFret(1, choosesString: true).Success);
        Assert.True(start.Entry.TypeFret(2, choosesString: true).Success);

        var note = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].Notes.Single();
        Assert.Equal(12, (int)note.Fret);
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_OnAnExistingNote_KeepsTheNotesLengthWhateverIsChosen()
    {
        var start = Start(Song("0.6.2 2.6.4 3.6.4 |"));
        ChooseLengthAtTheEnd(start, Duration.Sixteenth);

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("7.6.2 2.6.4 3.6.4 |"));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_ASecondDigitInTimeMakesATwoDigitFretOnTheSameNoteInOneStep()
    {
        var start = Start(TwoEmptyBars);

        start.Entry.TypeFret(1);
        start.Clock.Pass(TimeSpan.FromMilliseconds(600));
        Assert.True(start.Entry.TypeFret(2).Success);

        AssertSaved(start.Score, Song("12.6.4 r.2{d} | r.1 |"));
        Assert.Equal((1, 0, 0), (start.History.UndoSteps, start.Cursor.Bar, start.Cursor.Beat));
        start.History.Undo();
        Assert.Empty(NotesOfBeat(start.Score, 0, 0));
    }

    private static List<(double String, double Fret)> NotesOfTrack(Score score, int track, int voice = 0, int staff = 0) =>
        score.Tracks[track].Staves[staff].Bars[0].Voices[voice].Beats[0].Notes.Select(note => (note.String, note.Fret)).ToList();

    [Fact]
    public void TypeFret_ADigitAfterGoingToAnotherTrack_IsNotJoinedWithTheDigitBefore()
    {
        var start = Start(TwoTracks);

        start.Entry.TypeFret(1);
        start.Cursor.GoToTrack(1);
        start.Entry.TypeFret(2);

        Assert.Equal([(1d, 1d)], NotesOfTrack(start.Score, 0));
        Assert.Equal([(1d, 2d)], NotesOfTrack(start.Score, 1));
        Assert.Equal(2, start.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_ADigitAfterChoosingAnotherVoice_IsNotJoinedWithTheDigitBefore()
    {
        var start = Start(Song("r.1 |"));

        start.Entry.TypeFret(1);
        Assert.True(start.Cursor.SetVoice(2).Success);
        start.Entry.TypeFret(2);

        Assert.Equal([(1d, 1d)], NotesOfTrack(start.Score, 0));
        Assert.Equal([(1d, 2d)], NotesOfTrack(start.Score, 0, voice: 1));
    }

    [Fact]
    public void TypeFret_ADigitAfterGoingToTheOtherStaffOfTheTrack_IsNotJoinedWithTheDigitBefore()
    {
        var start = Start("\\title \"T\" . \\track \"G\" \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 r r r r | \\staff{tabs} \\tuning E4 B3 G3 D3 A2 E2 :4 r r r r |");
        var lower = start.Score.Tracks[0].Staves[1].Bars[0].Voices[0].Beats[0];

        start.Entry.TypeFret(1);
        start.Cursor.MoveTo(lower, StaffKind.Tab, LowestString, null);
        start.Entry.TypeFret(2);

        Assert.Equal([(1d, 1d)], NotesOfTrack(start.Score, 0));
        Assert.Equal([(1d, 2d)], NotesOfTrack(start.Score, 0, staff: 1));
    }

    [Fact]
    public void TypeFret_OnTheStaff_ADigitTwoLinesHigher_MakesASecondNoteOfTheChord()
    {
        var start = Start(Song("0.6 2.6 3.6 r |"), StaffKind.Standard, beat: 3, pitch: 52);

        start.Entry.TypeFret(1, choosesString: true);
        // Two lines up is four steps (lines and spaces); fret 3 then sounds nearest on another string than fret 1.
        for (int step = 0; step < 4; step++)
        {
            start.Cursor.PitchStep(1);
        }

        start.Entry.TypeFret(3, choosesString: true);

        var frets = NotesOfBeat(start.Score, 0, 3).Select(note => note.Fret).Order().ToList();
        Assert.Equal([1d, 3d], frets);
        Assert.Equal(2, start.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_TheTimeBetweenTheDigitsDoesNotGoBack_WhenWindowsSetsItsClock()
    {
        var start = Start(Song("r.1 |"));

        start.Entry.TypeFret(1);
        start.Clock.Pass(TimeSpan.FromMilliseconds(1100));
        start.Clock.SetWallClockBack(TimeSpan.FromHours(1));
        start.Entry.TypeFret(2);

        Assert.Equal([(1d, 2d)], NotesOfBeat(start.Score, 0, 0));
    }

    [Fact]
    public void TypeFret_ALateSecondDigitOrOneTheStringLacksReplacesTheFretOfTheSameNote()
    {
        var late = Start(Song("r.1 |"));
        late.Entry.TypeFret(1);
        late.Clock.Pass(TimeSpan.FromMilliseconds(1100));
        late.Entry.TypeFret(2);
        Assert.Equal([(1d, 2d)], NotesOfBeat(late.Score, 0, 0));
        Assert.Equal(2, late.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);

        var tooHigh = Start(Song("r.1 |"));
        tooHigh.Entry.TypeFret(3);
        tooHigh.Entry.TypeFret(0);
        Assert.Equal([(1d, 0d)], NotesOfBeat(tooHigh.Score, 0, 0));
        Assert.Equal(2, tooHigh.History.UndoSteps);
    }

    [Fact]
    public void TypeFret_OnATrackWithoutStringsSaysWhatToDoInstead()
    {
        var start = Start("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");

        var result = start.Entry.TypeFret(5);

        Assert.False(result.Success);
        Assert.Equal("This track has no strings: type a letter A to G, or press Tab to type on the staff.", result.Message);
        Assert.Equal(0, start.History.UndoSteps);
    }

    [Fact]
    public void TabAndStaffGiveTheSameNote()
    {
        const string Quarters = "r r r r |";
        var tab = Start(Song(Quarters));
        tab.Entry.TypeFret(5);

        var staff = Start(Song(Quarters), StaffKind.Standard);
        staff.Entry.TypeString(LowestStringLabel);
        staff.Entry.TypeLetter('A');

        Assert.Equal(EditTestHelper.NoteFacts(tab.Score), EditTestHelper.NoteFacts(staff.Score));
        AssertSaved(staff.Score, Song("5.6 r r r |"));
    }

    [Fact]
    public void TypeLetter_OnAPianoTrack_EntersTheNotes_AndTheyReopenAtTheSamePitch()
    {
        var piano = Start("\\title \"T\" . \\track \"Piano\" \\instrument piano :4 C4 r r r |", StaffKind.Standard);
        piano.Cursor.NextBeat();

        Assert.True(piano.Entry.TypeLetter('E').Success);
        Assert.True(piano.Entry.TypeLetter('G').Success);

        var expected = new[] { 60d, 64d, 67d };
        var beats = piano.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(expected, beats.Take(3).Select(beat => beat.Notes.Single().RealValue));
        var reopened = TestSongs.RoundTrip(piano.Score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(expected, reopened.Take(3).Select(beat => beat.Notes.Single().RealValue));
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
    public void Length_FirstGivesTheNextNewNoteItAndPitchFirstChangesTheNote()
    {
        var first = Start(Song("0.6 2.6 3.6 0.6 |"), beat: 3);
        first.Cursor.NextBeat();
        first.Entry.SetLength(Duration.Eighth);
        first.Entry.TypeFret(5);
        Assert.Equal(Duration.Eighth, first.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Duration);

        var second = Start(Song("5.6.2 r.2 |"));
        Assert.True(second.Entry.SetLength(Duration.Quarter).Success);
        AssertSaved(second.Score, Song("5.6 r r.2 |"));
    }

    [Fact]
    public void Length_ALongerNoteThanTheBarHasRoomForPushesTheMusicOnInOneUndoStep()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"));
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.SetLength(Duration.Half).Success);

        AssertSaved(start.Score, Song("0.6.2 2.6.4 3.6.4 | 0.6.4 r.2{d} |"));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void Length_OnARestChangesTheRestAndTakesTheRestsAfterItInOneUndoStep()
    {
        var start = Start(Song("r.8 r.8 r.8 r.8 r.8 r.8 r.8 r.8 |"));
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.SetLength(Duration.Whole).Success);

        AssertSaved(start.Score, Song("r.1 |"));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void Length_OnARestWithANoteInTheWayIsRefusedAndChangesNothing()
    {
        var start = Start(Song("r.8 r.8 0.6.4 r.2 |"));
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.SetLength(Duration.Half);

        Assert.Equal("Bar 1 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        Assert.Equal(0, start.History.UndoSteps);
    }

    [Fact]
    public void Length_AtTheEndOfTheSongOnlyChoosesTheNextLength()
    {
        var start = Start(Song("r r r r |"), beat: 3);
        start.Cursor.NextBeat();
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.SetLength(Duration.Half).Success);

        Assert.Equal(Duration.Half, start.Entry.Length);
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
    public void Entry_KeepsTheOtherNotesOfTheBeatAndTheCursorStaysUntilRightMovesOn()
    {
        var start = Start("\\title \"T\" . :4 (0.6 2.5) 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |", bar: 0, beat: 0);
        start.Entry.TypeFret(7);
        Assert.Equal([(1d, 7d), (2d, 2d)], NotesOfBeat(start.Score, 0, 0));
        Assert.Equal((0, 0), (start.Cursor.Bar, start.Cursor.Beat));

        start.Cursor.BarEnd();
        start.Entry.TypeFret(1);
        Assert.Equal((0, 3), (start.Cursor.Bar, start.Cursor.Beat));
        start.Clock.Pass(TwoDigitPause);
        start.Entry.TypeFret(2);
        Assert.Equal((0, 3), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal([(1d, 2d)], NotesOfBeat(start.Score, 0, 3));
    }

    [Fact]
    public void TypeFret_ChordTypedOnTwoStringsKeepsBothNotesAndEachEditIsOneUndoStep()
    {
        var start = Start(Song("r.1 |"));
        var empty = EditTestHelper.SavedContent(start.Score);
        start.Entry.TypeFret(5);
        var oneNote = EditTestHelper.SavedContent(start.Score);
        start.Clock.Pass(TwoDigitPause);
        start.Cursor.StringUp();

        Assert.True(start.Entry.TypeFret(7).Success);

        AssertSaved(start.Score, Song("(5.6 7.5).4 r.2{d} |"));
        Assert.Equal(2, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(oneNote, EditTestHelper.SavedContent(start.Score));
        start.History.Undo();
        Assert.Equal(empty, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void Entry_AtTheEndOfTheSongAddsABarInEveryTrackAndUndoesInOneStep()
    {
        var start = Start(TwoTracks, bar: 0, beat: 3);
        start.Cursor.NextBeat();
        Assert.True(start.Cursor.IsAtEnd);
        start.Entry.TypeFret(1);
        start.Cursor.LastItem();
        start.Cursor.NextBeat();
        Assert.True(start.Cursor.IsAtEnd);
        start.Clock.Pass(TwoDigitPause);
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(2).Success);

        Assert.All(start.Score.Tracks, track => Assert.Equal(3, track.Staves[0].Bars.Count));
        Assert.Equal((2, 0), (start.Cursor.Bar, start.Cursor.Beat));
        Assert.Equal(2, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_ATwoDigitFretAtTheEndOfTheSongTakesBackTheAddedBar()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"), bar: 0, beat: 3);
        start.Cursor.NextBeat();
        Assert.True(start.Cursor.IsAtEnd);
        start.Entry.TypeFret(0);
        Assert.Equal((1, 0), (start.Cursor.Bar, start.Cursor.Beat));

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

        AssertSaved(start.Score, Song("0.6 7.6 2.6 3.6 | 0.6 5.6 5.6 5.6 | 5.6 r.2{d} |"));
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
        ChooseLengthAtTheEnd(start, Duration.Half);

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
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.FillBar().Success);

        AssertSaved(start.Score, Song("0.6 2.6 r.8 r.4{d} | 5.6.4 5.6 5.6 5.6 |"));
        Assert.Equal("This bar is already full.", start.Entry.FillBar().Message);
    }

    /// <summary>Delete on a rest in a bar of the song: the beat becomes empty space, as the editor leaves it.</summary>
    private static void LeaveGapAt(Setup start, int bar, int beat)
    {
        var position = new BeatPosition(0, 0, bar, 0, beat);
        Assert.True(start.History.Do(new DeleteSelectionCommand([new SelectedItem(position, null)])).Success);
        start.Cursor.Refresh();
    }

    private static List<(bool IsEmpty, Duration Duration, int Dots, int Notes)> Beats(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => (beat.IsEmpty, beat.Duration, (int)beat.Dots, beat.Notes.Count)).ToList();

    private static List<double> NoteStarts(Score score, int bar) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.PlaybackStart).ToList();

    [Fact]
    public void TypeFret_InEmptySpaceShorterThanTheSpace_MakesANoteOfTheChosenLength_TheRestStaysEmpty_InOneUndoStep()
    {
        var start = Start(Song("0.6 r 2.6 3.6 |"), beat: 1);
        LeaveGapAt(start, 0, 1);
        var emptyBefore = Beats(start.Score, 0);
        var before = EditTestHelper.SavedContent(start.Score);
        int undoStepsBefore = start.History.UndoSteps;
        ChooseLengthAtTheEnd(start, Duration.Eighth);

        Assert.True(start.Entry.TypeFret(4).Success);

        Assert.Equal(
            [(false, Duration.Quarter, 0, 1), (false, Duration.Eighth, 0, 1), (true, Duration.Eighth, 0, 0), (false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1)],
            Beats(start.Score, 0));
        Assert.Equal([0d, 960d, 1920d, 2880d], NoteStarts(start.Score, 0));
        Assert.Equal(undoStepsBefore + 1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(emptyBefore, Beats(start.Score, 0));
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeLetter_InEmptySpaceShorterThanTheSpace_MakesANoteOfTheChosenLength_TheRestStaysEmpty_InOneUndoStep()
    {
        var start = Start(Song("0.6 r 2.6 3.6 |"), StaffKind.Standard, beat: 1);
        LeaveGapAt(start, 0, 1);
        var emptyBefore = Beats(start.Score, 0);
        int undoStepsBefore = start.History.UndoSteps;
        ChooseLengthAtTheEnd(start, Duration.Eighth);
        start.Entry.TypeString(LowestStringLabel);

        Assert.True(start.Entry.TypeLetter('A').Success);

        Assert.Equal(
            [(false, Duration.Quarter, 0, 1), (false, Duration.Eighth, 0, 1), (true, Duration.Eighth, 0, 0), (false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1)],
            Beats(start.Score, 0));
        Assert.Equal(undoStepsBefore + 1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(emptyBefore, Beats(start.Score, 0));
    }

    [Fact]
    public void TypeFret_InEmptySpaceOfTheChosenLength_MakesANoteAndNothingStaysEmpty()
    {
        var start = Start(Song("0.6 r 2.6 3.6 |"), beat: 1);
        LeaveGapAt(start, 0, 1);

        Assert.True(start.Entry.TypeFret(4).Success);

        Assert.Equal([(false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1)], Beats(start.Score, 0));
        Assert.False(BarRules.HasEmptySpace(start.Score.Tracks[0].Staves[0].Bars[0]));
    }

    [Fact]
    public void TypeFret_InEmptySpaceMadeOfTwoGaps_TakesTheChosenLengthAcrossThem_AndLeavesTheRestEmpty()
    {
        var start = Start(Song("0.6 r r 3.6 |"), beat: 1);
        LeaveGapAt(start, 0, 1);
        LeaveGapAt(start, 0, 2);
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.TypeFret(4).Success);

        Assert.Equal([(false, Duration.Quarter, 0, 1), (false, Duration.Half, 0, 1), (false, Duration.Quarter, 0, 1)], Beats(start.Score, 0));
        Assert.Equal([0d, 960d, 2880d], NoteStarts(start.Score, 0));
    }

    [Fact]
    public void TypeFret_InEmptySpaceAtTheBarEndWithMoreChosenLengthThanTheBarHasLeft_FillsTheBarAndTiesIntoTheNextBar_InOneUndoStep()
    {
        var start = Start(Song("0.6 2.6 3.6 r | r r r r |"), beat: 3);
        LeaveGapAt(start, 0, 3);
        var emptyBefore = Beats(start.Score, 0);
        var before = EditTestHelper.SavedContent(start.Score);
        int undoStepsBefore = start.History.UndoSteps;
        ChooseLengthAtTheEnd(start, Duration.Whole);

        Assert.True(start.Entry.TypeFret(4).Success);

        AssertSaved(start.Score, Song("0.6 2.6 3.6 4.6 | -.6.2{d} r.4 |"));
        Assert.False(start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3].IsEmpty);
        Assert.Equal(undoStepsBefore + 1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(emptyBefore, Beats(start.Score, 0));
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_InEmptySpaceLeftAtTheBarEnd_WithAShorterChosenLength_KeepsTheEndEmpty()
    {
        var start = Start(Song("0.6 2.6 3.6 r | 7.6 7.6 7.6 7.6 |"), beat: 3);
        LeaveGapAt(start, 0, 3);
        ChooseLengthAtTheEnd(start, Duration.Eighth);

        Assert.True(start.Entry.TypeFret(4).Success);

        Assert.Equal(
            [(false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1), (false, Duration.Quarter, 0, 1), (false, Duration.Eighth, 0, 1), (true, Duration.Eighth, 0, 0)],
            Beats(start.Score, 0));
        Assert.True(BarRules.HasEmptySpace(start.Score.Tracks[0].Staves[0].Bars[0]));
    }

    /// <summary>The voice holds the one short beat a Guitar Pro file has for a bar a track does not play.</summary>
    internal static void MakeUnused(Score score, int bar, Duration standIn, int track = 0, int voiceIndex = 0)
    {
        var voice = score.Tracks[track].Staves[0].Bars[bar].Voices[voiceIndex];
        voice.Beats.Clear();
        voice.AddBeat(new Beat { IsEmpty = true, Duration = standIn, Id = new IdSource(score).TakeBeatId() });
        BarRules.Finish([voice.Bar]);
    }

    /// <summary>One word per beat of bar 0: "e4" empty space, "r4" a rest, "5/4" fret and length; a dot follows the length.</summary>
    private static List<string> FirstBar(Score score, int voiceIndex = 0) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[voiceIndex].Beats.Select(beat =>
            (beat.IsEmpty ? "e" : beat.Notes.Count == 0 ? "r" : $"{(int)beat.Notes[0].Fret}/") + (int)beat.Duration + new string('.', (int)beat.Dots))];

    private static double FirstBarTicks(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Sum(beat => beat.DisplayDuration);

    private static Setup StartUnused(string song, Duration standIn)
    {
        var start = Start(song);
        MakeUnused(start.Score, 0, standIn);
        start.Cursor.Refresh();
        return start;
    }

    private const string TwoRestBars = "\\title \"T\" . :4 r r r r | r r r r |";

    [Theory]
    [InlineData(Duration.Quarter)]
    [InlineData(Duration.Sixteenth)]
    public void UnusedBar_FourQuartersTypedStayInTheBar(Duration standIn)
    {
        var start = StartUnused(TwoRestBars, standIn);

        foreach (int fret in new[] { 5, 7, 5, 7 })
        {
            Assert.True(start.Entry.TypeFret(fret).Success);
            start.Clock.Pass(TwoDigitPause);
            start.Cursor.NextBeat();
        }

        Assert.Equal(["5/4", "7/4", "5/4", "7/4"], FirstBar(start.Score));
        Assert.Equal(2, start.Score.MasterBars.Count);
        var reopened = TestSongs.RoundTrip(start.Score);
        Assert.Equal(["5/4", "7/4", "5/4", "7/4"], FirstBar(reopened));
    }

    [Fact]
    public void UnusedBar_AHalfNoteLeavesHalfABarOfEmptySpace_AndOneUndoGivesTheBarBack()
    {
        var start = StartUnused(TwoRestBars, Duration.Quarter);
        var voice = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0];
        voice.Beats[0].Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 30 });
        var before = EditTestHelper.SavedContent(start.Score);
        Assert.True(start.Entry.SetLength(Duration.Half).Success);

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal(["5/2", "e2"], FirstBar(start.Score));
        Assert.Single(voice.Beats[0].Automations, mark => mark.Value == 30);
        Assert.True(start.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
        Assert.True(voice.IsEmpty);
        Assert.True(start.History.Redo().Success);
        Assert.Equal(["5/2", "e2"], FirstBar(start.Score));
    }

    [Fact]
    public void UnusedBar_InSixEight_AnEighthLeavesTheOtherFiveEighthsEmpty()
    {
        var start = StartUnused("\\title \"T\" . \\ts 6 8 :8 r r r r r r |", Duration.Eighth);
        Assert.True(start.Entry.SetLength(Duration.Eighth).Success);

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal("5/8", FirstBar(start.Score)[0]);
        Assert.Equal(2400, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.IsEmpty).Sum(beat => beat.DisplayDuration));
    }

    [Fact]
    public void UnusedBar_OfAPickupKeepsThePickupsLength()
    {
        var start = Start("\\title \"T\" . \\track \"A\" :4 r r r r | r r r r | \\track \"B\" :8 5.6 | r.1 |");
        start.Score.MasterBars[0].IsAnacrusis = true;
        MakeUnused(start.Score, 0, Duration.Quarter);
        BarRules.Finish(start.Score.Tracks[1].Staves[0].Bars);
        start.Cursor.Refresh();
        Assert.True(start.Entry.SetLength(Duration.Eighth).Success);

        Assert.True(start.Entry.TypeFret(3).Success);

        Assert.Equal(["3/8"], FirstBar(start.Score));
        Assert.Equal(480, start.Score.MasterBars[0].CalculateDuration());
    }

    [Fact]
    public void UnusedBar_OfAPickupWithNothingInAnyTrack_GetsTheStandInsLength()
    {
        var start = Start(TwoRestBars);
        start.Score.MasterBars[0].IsAnacrusis = true;
        MakeUnused(start.Score, 0, Duration.Quarter);
        start.Cursor.Refresh();

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal(["5/4"], FirstBar(start.Score));
    }

    [Fact]
    public void UnusedBar_InVoiceOneBesideAVoiceTwoWithMusic_TakesTheWholeBar()
    {
        var start = StartUnused("\\title \"T\" . \\voice :4 r r r r | \\voice :2 0.5 0.5 |", Duration.Quarter);

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal("5/4", FirstBar(start.Score)[0]);
        Assert.Equal(3840, FirstBarTicks(start.Score));
        Assert.Equal(["0/2", "0/2"], FirstBar(start.Score, 1));
    }

    [Theory]
    [InlineData("letter")]
    [InlineData("MIDI step")]
    [InlineData("rest")]
    [InlineData("insert mode")]
    [InlineData("insert mode rest")]
    public void UnusedBar_EveryKindOfEntryLeavesAFullBar(string entry)
    {
        var start = StartUnused(TwoRestBars, Duration.Sixteenth);
        start.Entry.IsInsertMode = entry.StartsWith("insert", StringComparison.Ordinal);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = entry switch
        {
            "letter" => start.Entry.TypeLetter('c'),
            "MIDI step" => start.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(LowA, 90)])),
            "insert mode" => start.Entry.TypeFret(5),
            _ => start.Entry.EnterRest(),
        };

        Assert.True(result.Success, result.Message);
        Assert.Equal(3840, FirstBarTicks(start.Score));
        Assert.Equal(960, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].DisplayDuration);
        Assert.False(start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].IsEmpty);
        Assert.Equal(2, start.Score.MasterBars.Count);
        Assert.True(start.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void UnusedBar_ADrumHitLeavesAFullBar()
    {
        var start = StartUnused("\\title \"T\" . \\track \"D\" \\instrument percussion :4 r r r r | r r r r |", Duration.Quarter);

        Assert.True(start.Entry.EnterNote(position => new AddDrumHitCommand(position, 36)).Success);

        Assert.Single(start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
        Assert.Equal(3840, FirstBarTicks(start.Score));
    }

    [Fact]
    public void UnusedBar_ANoteLongerThanTheBarGoesOnIntoTheNextBar()
    {
        var start = StartUnused("\\title \"T\" . \\ts 3 4 :4 r r r | r r r |", Duration.Quarter);
        Assert.True(start.Entry.SetLength(Duration.Whole).Success);

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal(["5/2."], FirstBar(start.Score));
        Assert.True(start.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);
    }

    [Fact]
    public void UnusedBar_TakesAPaste_AndUndoGivesTheStandInBack()
    {
        var source = TestSongs.FromAlphaTex(Song("3.6 r r r |"));
        var copied = ClipboardContent.Copy(source, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], out string problem);
        Assert.Equal("", problem);
        var score = TestSongs.FromAlphaTex(TwoRestBars);
        MakeUnused(score, 0, Duration.Quarter);
        var before = EditTestHelper.SavedContent(score);
        var command = new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 0));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("3/4", FirstBar(score)[0]);
        Assert.Equal(3840, FirstBarTicks(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(score.Tracks[0].Staves[0].Bars[0].Voices[0].IsEmpty);
    }

    private const string Keys = "\\title \"T\" . \\track \"K\" \\instrument 0 ";
    private const string ThreeQuartersAndARest = Keys + ":4 C4 D4 E4 r | r r r r |";
    private const int A4 = 69;

    /// <summary>One voice of a bar as text: "69/4" a note, "~69/4" its held part, "r/2." a dotted half rest.</summary>
    private static string Written(Score score, int bar, int voice = 0) =>
        string.Join(" ", score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats.Select(Describe));

    private static string Describe(Beat beat)
    {
        string notes = beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => $"{(note.IsTieDestination ? "~" : "")}{(int)note.RealValue}"));
        return $"{notes}/{(int)beat.Duration}{new string('.', (int)beat.Dots)}";
    }

    /// <summary>A song whose time signature is named before the first beat, where alphaTex wants it.</summary>
    private static string Timed(string bars) => "\\title \"T\" . " + bars;

    private static (int Bar, int Beat) At(EditorCursor cursor) => (cursor.Bar, cursor.Beat);

    [Fact]
    public void TypeLetter_AfterANoteHeldOverTheBarLine_TheCursorStandsBehindIt_SoTheNextNoteDoesNotCutIt()
    {
        var start = Start(ThreeQuartersAndARest, StaffKind.Standard, beat: 3);
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.TypeLetter('A').Success);
        Assert.Equal((1, 1), At(start.Cursor));
        Assert.True(start.Entry.TypeLetter('B').Success);

        Assert.Equal("60/4 62/4 64/4 69/4", Written(start.Score, 0));
        Assert.Equal("~69/4 71/2 r/4", Written(start.Score, 1));
        Assert.Equal((1, 2), At(start.Cursor));
    }

    [Fact]
    public void EnterCursorPitch_AfterAHeldNote_GoesPastTheHeldPart()
    {
        var start = Start(ThreeQuartersAndARest, StaffKind.Standard, beat: 3, pitch: A4);
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.EnterCursorPitch().Success);
        start.Cursor.PitchStep(1);
        Assert.True(start.Entry.EnterCursorPitch().Success);

        Assert.Equal("~69/4 71/2 r/4", Written(start.Score, 1));
    }

    [Fact]
    public void EnterRest_AfterAHeldNote_DoesNotCutIt()
    {
        var start = Start(ThreeQuartersAndARest, StaffKind.Standard, beat: 3);
        ChooseLengthAtTheEnd(start, Duration.Half);
        start.Entry.TypeLetter('A');

        Assert.True(start.Entry.EnterRest().Success);

        Assert.Equal("60/4 62/4 64/4 69/4", Written(start.Score, 0));
        Assert.Equal("~69/4 r/2 r/4", Written(start.Score, 1));
    }

    [Fact]
    public void TypeLetter_OnAHeldPartTheUserWentTo_TypesOverIt()
    {
        var start = Start(ThreeQuartersAndARest, StaffKind.Standard, beat: 3);
        ChooseLengthAtTheEnd(start, Duration.Half);
        start.Entry.TypeLetter('A');
        start.Cursor.PreviousBeat();

        Assert.True(start.Entry.TypeLetter('B').Success);

        Assert.Equal("60/4 62/4 64/4 69/4", Written(start.Score, 0));
        Assert.Equal("71/4 r/4 r/4 r/4", Written(start.Score, 1));
    }

    [Fact]
    public void Undo_OfTheNoteAfterAHeldNote_GivesTheHeldNoteBackWhole_WithTheCursorWhereItWas()
    {
        var screen = LowerStaffSongs.Open(TestSongs.FromAlphaTex(ThreeQuartersAndARest));
        var rest = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[3];
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        screen.Entry.SetLength(Duration.Half);
        screen.Cursor.MoveTo(rest, StaffKind.Standard, null, null);
        screen.Entry.TypeLetter('A');
        var afterA = EditTestHelper.SavedContent(screen.Score);
        var placeAfterA = screen.Cursor.Place;
        screen.Entry.TypeLetter('B');
        var afterB = EditTestHelper.SavedContent(screen.Score);
        var placeAfterB = screen.Cursor.Place;

        Assert.True(screen.Undo().Success);

        Assert.Equal(afterA, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal((1, 1), (placeAfterA.Bar, placeAfterA.Beat));
        Assert.Equal(placeAfterA, screen.Cursor.Place);
        Assert.True(screen.Redo().Success);
        Assert.Equal(afterB, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(placeAfterB.Bar, screen.Cursor.Bar);
    }

    [Theory]
    [InlineData("\\ts 2 4 :4 C4 r | r r | r r |", 1, "~69/2", 2, 1)]
    [InlineData("\\ts 3 8 :8 C4 r r | r r r | r r r | r r r |", 1, "~69/4.", 3, 0)]
    [InlineData("\\ts 5 8 :8 C4 D4 E4 F4 r | r r r r r | r r r r r |", 4, "~69/2 ~69/8", 2, 2)]
    public void TypeLetter_AWholeNoteOverTwoBarLines_TheCursorGoesPastEveryHeldPart(string bars, int beat, string secondBar, int cursorBar, int cursorBeat)
    {
        var start = Start(Keys + bars, StaffKind.Standard, beat: beat, pitch: A4);
        ChooseLengthAtTheEnd(start, Duration.Whole);

        Assert.True(start.Entry.EnterCursorPitch().Success);

        Assert.Equal(secondBar, Written(start.Score, 1));
        Assert.Equal((cursorBar, cursorBeat), At(start.Cursor));
        Assert.Empty(start.Cursor.CurrentBeat!.Notes);
    }

    [Fact]
    public void TypeLetter_QuartersAfterAnEighth_TheNoteOverTheBarLineStaysWhole_AndTheMelodyKeepsItsPlace()
    {
        var start = Start(Keys + "r.1 | r.1 | r.1 |", StaffKind.Standard);
        ChooseLengthAtTheEnd(start, Duration.Eighth);
        Assert.True(start.Entry.TypeLetter('C').Success);
        Assert.True(start.Entry.SetLength(Duration.Quarter).Success);

        foreach (char letter in "DEFGAB")
        {
            Assert.True(start.Entry.TypeLetter(letter).Success);
        }

        Assert.EndsWith("/8", Written(start.Score, 0));
        Assert.Equal(5, start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        Assert.StartsWith("~", Written(start.Score, 1));
        var secondBar = start.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        Assert.Equal([Duration.Eighth, Duration.Quarter, Duration.Quarter], secondBar.Take(3).Select(beat => beat.Duration));
        Assert.All(secondBar.Skip(1).Take(2), beat => Assert.False(beat.Notes.Single().IsTieDestination));
        Assert.Equal((1, 3), At(start.Cursor));
    }

    [Fact]
    public void EnterCursorPitch_WhenTheHeldPartFillsTheLastBar_TheCursorStandsAtTheEnd_AndTheNextNoteAddsBars()
    {
        var start = Start(Keys + "\\ts 2 4 :4 r r |", StaffKind.Standard, pitch: A4);
        ChooseLengthAtTheEnd(start, Duration.Whole);

        Assert.True(start.Entry.EnterCursorPitch().Success);
        Assert.True(start.Cursor.IsAtEnd);
        Assert.True(start.Entry.EnterCursorPitch().Success);

        Assert.Equal(4, start.Score.MasterBars.Count);
        Assert.Equal("~69/2", Written(start.Score, 1));
        Assert.Equal("69/2", Written(start.Score, 2));
        Assert.Equal("~69/2", Written(start.Score, 3));
    }

    [Fact]
    public void EnterCursorPitch_InVoiceTwo_GoesPastTheHeldPart()
    {
        var start = Start(Keys + ":4 C4 r r r | r r r r | \\voice :4 E4 E4 E4 r | r r r r |", StaffKind.Standard, pitch: A4);
        start.Cursor.SetVoice(2);
        start.Cursor.BarEnd();
        ChooseLengthAtTheEnd(start, Duration.Half);

        Assert.True(start.Entry.EnterCursorPitch().Success);

        Assert.Equal("64/4 64/4 64/4 69/4", Written(start.Score, 0, voice: 1));
        Assert.StartsWith("~69/4", Written(start.Score, 1, voice: 1));
        Assert.Equal((1, 1), At(start.Cursor));
    }

    [Fact]
    public void TypeFret_ATwoDigitFretInInsertModeCutAtTheBarLine_IsOneNoteAtThePlaceOfTheFirstDigit()
    {
        var start = Start(Song("0.6 2.6 3.6 r | r r r r |"), beat: 3);
        ChooseLengthAtTheEnd(start, Duration.Half);
        start.Entry.IsInsertMode = true;
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(1).Success);
        Assert.True(start.Entry.TypeFret(2).Success);

        Assert.Equal([(1d, 12d)], NotesOfBeat(start.Score, 0, 3));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_ATwoDigitFretAsTheFirstNoteOfVoiceTwoInInsertMode_StaysAtItsPlace()
    {
        var start = Start(Timed("\\ts 2 4 :4 0.6 0.6 | 0.6 0.6 | 0.6 0.6 |"));
        start.Cursor.SetVoice(2);
        ChooseLengthAtTheEnd(start, Duration.Whole);
        start.Entry.IsInsertMode = true;
        var before = EditTestHelper.SavedContent(start.Score);

        Assert.True(start.Entry.TypeFret(1).Success);
        Assert.Equal((2, 0), At(start.Cursor));
        Assert.True(start.Entry.TypeFret(2).Success);

        var first = start.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[0];
        Assert.Equal(12d, Assert.Single(first.Notes).Fret);
        Assert.Equal((2, 0), At(start.Cursor));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    /// <summary>The song with the cursor behind its last beat and the length chosen there.</summary>
    private static Setup StartAtTheEnd(string song, Duration length, StaffKind kind = StaffKind.Tab)
    {
        var start = Start(song, kind, pitch: A4);
        start.Cursor.LastItem();
        start.Cursor.NextBeat();
        Assert.True(start.Entry.SetLength(length).Success);
        return start;
    }

    [Fact]
    public void TypeFret_AWholeNoteAtTheEndOfAThreeQuarterSong_IsHeldIntoASecondNewBar_InOneUndoStep()
    {
        var start = StartAtTheEnd(Timed("\\ts 3 4 :4 0.6 0.6 0.6 |"), Duration.Whole);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.TypeFret(5);

        Assert.True(result.Success, result.Message);
        Assert.Equal("45/2.", Written(start.Score, 1));
        Assert.StartsWith("~45/4 ", Written(start.Score, 2));
        Assert.Equal((1, 0), At(start.Cursor));
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypeFret_TwoDigitsAtTheEndWithALengthLongerThanTheBar_MakeOneNote()
    {
        var start = StartAtTheEnd(Timed("\\ts 3 4 :4 0.6 0.6 0.6 |"), Duration.Whole);

        start.Entry.TypeFret(1);
        Assert.True(start.Entry.TypeFret(2).Success);

        Assert.Equal(3, start.Score.MasterBars.Count);
        Assert.Equal("52/2.", Written(start.Score, 1));
        Assert.StartsWith("~52/4 ", Written(start.Score, 2));
        Assert.Equal(1, start.History.UndoSteps);
    }

    [Fact]
    public void TypeLetter_TwoLettersAtTheEndWithALengthLongerThanTheBar_BothKeepTheirLength()
    {
        var start = StartAtTheEnd(Keys + "\\ts 3 4 :4 C4 r r |", Duration.Whole, StaffKind.Standard);

        Assert.True(start.Entry.EnterCursorPitch().Success);
        Assert.Equal((2, 1), At(start.Cursor));
        Assert.True(start.Entry.TypeLetter('B').Success);

        Assert.Equal("69/2.", Written(start.Score, 1));
        Assert.Equal("~69/4 71/2", Written(start.Score, 2));
        Assert.Equal("~71/2 r/4", Written(start.Score, 3));
    }

    [Fact]
    public void AHalfNoteAndAHalfRestAtTheEndOfAThreeEighthSong_AreNotRefused()
    {
        var note = StartAtTheEnd(Timed("\\ts 3 8 :4 0.6.8 0.6.8 0.6.8 |"), Duration.Half);
        var rest = StartAtTheEnd(Timed("\\ts 3 8 :4 0.6.8 0.6.8 0.6.8 |"), Duration.Half);

        Assert.True(note.Entry.TypeFret(5).Success);
        Assert.True(rest.Entry.EnterRest().Success);

        Assert.Equal("45/4.", Written(note.Score, 1));
        Assert.StartsWith("~45/8 ", Written(note.Score, 2));
        Assert.Equal("r/1", Written(rest.Score, 1));
        Assert.Equal(2, rest.Score.MasterBars.Count);
        Assert.True(rest.Cursor.IsAtEnd);
    }

    [Fact]
    public void TypeFret_TheFirstNoteOfVoiceTwoAtTheEndAndInsideTheSong_IsHeldIntoTheNextBar()
    {
        var atTheEnd = Start(Timed("\\ts 3 4 :4 0.6 0.6 0.6 |"));
        atTheEnd.Cursor.SetVoice(2);
        atTheEnd.Cursor.LastItem();
        atTheEnd.Cursor.NextBeat();
        atTheEnd.Entry.SetLength(Duration.Whole);
        var inside = Start(Timed("\\ts 3 4 :4 0.6 0.6 0.6 | 0.6 0.6 0.6 |"));
        inside.Cursor.SetVoice(2);
        ChooseLengthAtTheEnd(inside, Duration.Whole);
        var before = EditTestHelper.SavedContent(inside.Score);

        var endResult = atTheEnd.Entry.TypeFret(5);
        var insideResult = inside.Entry.TypeFret(5);

        Assert.True(endResult.Success, endResult.Message);
        Assert.True(insideResult.Success, insideResult.Message);
        Assert.Equal("45/2.", Written(atTheEnd.Score, 1, voice: 1));
        Assert.StartsWith("~45/4 ", Written(atTheEnd.Score, 2, voice: 1));
        Assert.Equal("45/2.", Written(inside.Score, 0, voice: 1));
        Assert.StartsWith("~45/4 ", Written(inside.Score, 1, voice: 1));
        Assert.Equal((0, 0), At(inside.Cursor));
        Assert.Equal(1, inside.History.UndoSteps);
        inside.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(inside.Score));
    }

    [Theory]
    [InlineData(3, "45/4 r/2")]
    [InlineData(4, "45/4 r/2.")]
    public void TypeFret_AQuarterAtTheEnd_GivesTheSameBarAsBefore(int quarters, string expected)
    {
        var start = StartAtTheEnd(Timed($"\\ts {quarters} 4 :4 r |"), Duration.Quarter);

        Assert.True(start.Entry.TypeFret(5).Success);

        Assert.Equal(expected, Written(start.Score, 1));
    }

    private const string TripletNotes = "0.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.4 r.2 |";
    private const string TripletWithRest = "0.6.8 {tu 3} r.8 {tu 3} 3.6.8 {tu 3} r.4 r.2 |";
    private const int TypedA = 45;

    /// <summary>Each beat of the first bar as "pitches/length", with "t" for a tuplet beat and "g" for a grace beat.</summary>
    private static string Written(Score score) => string.Join(" ", score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat =>
        $"{(beat.Notes.Count == 0 ? "r" : string.Join("+", beat.Notes.Select(note => (int)note.RealValue)))}/{(int)beat.Duration}{(beat.TupletNumerator > 1 ? "t" : "")}{(beat.GraceType == GraceType.None ? "" : "g")}"));

    private static EditResult Typed(Setup start, string key) => key switch
    {
        "letter" => start.Entry.TypeLetter('A'),
        "digit" => start.Entry.TypeFret(5),
        "enter" => start.Entry.EnterCursorPitch(),
        _ => start.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(TypedA, 90)])),
    };

    private static void AssertOneUndoGivesTheSongBack(Setup start, Dictionary<string, string> before)
    {
        Assert.Equal(1, start.History.UndoSteps);
        start.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Theory]
    [InlineData(TripletNotes, "letter")]
    [InlineData(TripletNotes, "digit")]
    [InlineData(TripletNotes, "chord")]
    [InlineData(TripletWithRest, "letter")]
    [InlineData(TripletWithRest, "digit")]
    [InlineData(TripletWithRest, "chord")]
    public void TypingOverATripletBeat_PutsTheNoteInItsPlace_AndTheGroupStaysWhole(string bar, string key)
    {
        var start = Start(Song(bar), beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = Typed(start, key);

        Assert.True(result.Success, result.Message);
        Assert.Equal("40/8t 45/8t 43/8t r/4 r/2", Written(start.Score));
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Theory]
    [InlineData(TripletNotes, 1, "40/8t r/8t 43/8t r/4 r/2")]
    [InlineData("0.6.8 2.6.8 3.6.4 0.6.2 |", 0, "r/8 42/8 43/4 40/2")]
    public void TheRestKey_OnATupletOrShorterNote_KeepsItsLength_AndMovesOn(string bar, int beat, string expected)
    {
        var start = Start(Song(bar), beat: beat);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Written(start.Score));
        Assert.Equal(beat + 1, start.Cursor.Beat);
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Theory]
    [InlineData("gr", "letter")]
    [InlineData("gr", "enter")]
    [InlineData("gr", "chord")]
    [InlineData("gr ob", "letter")]
    [InlineData("gr ob", "enter")]
    [InlineData("gr ob", "chord")]
    public void TypingOverAGraceNote_WritesOnTheSameGraceBeat(string grace, string key)
    {
        var start = Start(Song("0.6 3.6.8{" + grace + "} 2.6.4 4.6 5.6 |"), beat: 1);
        start.Cursor.MoveTo(start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1], StaffKind.Standard, null, TypedA);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = Typed(start, key);

        Assert.True(result.Success, result.Message);
        Assert.Equal("40/4 45/8g 42/4 44/4 45/4", Written(start.Score));
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void TypingOverTheFirstOfTwoGraceNotes_ChangesThatOneOnly()
    {
        var start = Start(Song("0.6 3.6.16{gr} 5.6.16{gr} 2.6.4 4.6 5.6 |"), beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = Typed(start, "letter");

        Assert.True(result.Success, result.Message);
        Assert.Equal("40/4 45/16g 45/16g 42/4 44/4 45/4", Written(start.Score));
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void AChordPlayedOnADrumFlam_WritesOnTheGraceBeat()
    {
        var start = Start("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 38{gr} 38 r r |", beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);
        string beatsBefore = Written(start.Score);

        var result = start.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(36, 90)]));

        Assert.True(result.Success, result.Message);
        var beats = start.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.NotEqual(GraceType.None, beats[1].GraceType);
        // The pad adds its drum: the flam keeps the snare and gets the kick.
        Assert.Equal(2, beats[1].Notes.Count);
        var after = Written(start.Score).Split(' ');
        Assert.Equal(beatsBefore.Split(' ').Where((_, index) => index != 1), after.Where((_, index) => index != 1));
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Fact]
    public void TheRestKey_OnAGraceNote_TakesItOut_AndTheCursorStaysOnTheMainNote()
    {
        var start = Start(Song("0.6 3.6.8{gr} 2.6.4 4.6 5.6 |"), beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.Equal("40/4 42/4 44/4 45/4", Written(start.Score));
        Assert.Equal(1, start.Cursor.Beat);
        AssertOneUndoGivesTheSongBack(start, before);
    }

    [Theory]
    // The first of eight eighths, a dotted eighth, and the second note of a tie: the beat keeps its length and the others stay.
    [InlineData(":8 0.6 2.6 3.6 0.6 0.6 2.6 3.6 0.6 |", 0, "r8 2/8 3/8 0/8")]
    [InlineData("0.6.8{d} 2.6.16 3.6.4 0.6.4 0.6.4 |", 0, "r8. 2/16 3/4 0/4")]
    [InlineData("0.6.8 -.6.8 3.6.4 0.6.4 0.6.4 |", 1, "0/8 r8 3/4 0/4")]
    public void EnterRest_OnANoteShorterThanTheChosenLength_MakesItARestOfItsOwnLength_InOneUndoStep(string bar, int beat, string expected)
    {
        var start = Start("\\title \"T\" . " + bar, beat: beat);
        var before = EditTestHelper.SavedContent(start.Score);

        var result = start.Entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(expected, string.Join(' ', FirstBar(start.Score)));
        Assert.Equal(beat + 1, start.Cursor.Beat);
        Assert.Equal(1, start.History.UndoSteps);
        Assert.True(start.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void EnterRest_WithAnEighthChosenOnAQuarterNote_WritesAnEighthRest()
    {
        var start = Start(Song("0.6 2.6 3.6 0.6 |"));
        ChooseLengthAtTheEnd(start, Duration.Eighth);

        Assert.True(start.Entry.EnterRest().Success);

        Assert.Equal(["r8", "r8", "2/4", "3/4", "0/4"], FirstBar(start.Score));
    }

    [Fact]
    public void EnterRest_OnAnEighthRestBeforeARest_StillBecomesAQuarterRest()
    {
        var start = Start("\\title \"T\" . r.8 r.8 0.6.4 0.6.4 0.6.4 |");

        Assert.True(start.Entry.EnterRest().Success);

        Assert.Equal(["r4", "0/4", "0/4", "0/4"], FirstBar(start.Score));
    }

    [Fact]
    public void EnterRest_InRhythmMode_OnAShorterNote_IsRefusedAsBefore()
    {
        var start = Start("\\title \"T\" . :8 0.6 2.6 3.6 0.6 0.6 2.6 3.6 0.6 |");
        start.Entry.SetRhythmMode(true);
        var before = FirstBar(start.Score);

        var result = start.Entry.EnterRest();

        Assert.False(result.Success);
        Assert.Equal(before, FirstBar(start.Score));
    }

    private const string LostJoin = "Dropped 1 slide or hammer-on that lost its next note.";

    private static (bool Hammer, AlphaTab.Model.SlideOutType Slide) MarkOfFirst(Score score)
    {
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        return (note.IsHammerPullOrigin, note.SlideOutType);
    }

    [Theory]
    [InlineData("0.5{h} 3.5 r 5.5 |", false)]
    [InlineData("3.5{h} 0.5 r 5.5 |", false)]
    [InlineData("0.5{sl} 3.5 r 5.5 |", false)]
    [InlineData("0.5{ss} 3.5 r 5.5 |", false)]
    [InlineData("0.5{h} 3.5 r 5.5 |", true)]
    public void TypingOverTheSecondNoteOfAHammerOnOrSlide_OnTheSameString_KeepsTheMark(string bar, bool isPlayedChord)
    {
        var start = Start(Timed(bar), beat: 1);
        var mark = MarkOfFirst(start.Score);
        var before = EditTestHelper.SavedContent(start.Score);
        if (!isPlayedChord)
        {
            start.Entry.TypeString(5);
        }

        var result = isPlayedChord
            ? start.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(47, 90)]))
            : start.Entry.TypeLetter('B');

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal(mark, MarkOfFirst(start.Score));
        Assert.True(start.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }

    [Fact]
    public void TypingOverTheSecondNoteOfAHammerOn_OnAnotherString_TakesTheMarkOffAndSaysSo()
    {
        var start = Start(Timed("0.5{h} 3.5 r 5.5 |"), beat: 1);
        var before = EditTestHelper.SavedContent(start.Score);
        start.Entry.TypeString(6);

        var result = start.Entry.TypeLetter('A');

        Assert.True(result.Success, result.Message);
        Assert.Equal(LostJoin, result.Message);
        Assert.False(MarkOfFirst(start.Score).Hammer);
        Assert.True(start.History.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(start.Score));
    }
}
