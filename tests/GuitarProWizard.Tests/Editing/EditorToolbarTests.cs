using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing;

public class EditorToolbarTests
{
    // A guitar and a bass; the first guitar bar has only 3 of its 4 quarter notes (room for a dot).
    private const string Band =
        "\\title \"Toolbar\" . \\track \"Guitar\" :4 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 |";

    private static EditorScreen OpenScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Band), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    [Fact]
    public void LengthToggle_FollowsTheSelectedNote_AndUndoBringsItBack()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectBeat(BeatAt(screen, 0, 1));
        Assert.Equal(Duration.Quarter, toolbar.Length);

        var result = toolbar.SetLength(Duration.Eighth);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Duration.Eighth, toolbar.Length);
        Assert.Equal(Duration.Eighth, BeatAt(screen, 0, 1).Duration);
        Assert.True(screen.Undo().Success);
        Assert.Equal(Duration.Quarter, toolbar.Length);
        Assert.Equal(Duration.Quarter, BeatAt(screen, 0, 1).Duration);
    }

    [Fact]
    public void LengthWithNothingSelected_ChangesTheNoteUnderTheCursor()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);

        Assert.Equal(Duration.Eighth, toolbar.Length);
    }

    [Fact]
    public void DotToggle_TurnsTheDotOnAndOff()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectBeat(BeatAt(screen, 0, 0));
        Assert.False(toolbar.HasDot);

        Assert.True(toolbar.ToggleDot().Success);
        Assert.True(toolbar.HasDot);

        Assert.True(toolbar.ToggleDot().Success);
        Assert.False(toolbar.HasDot);
    }

    [Fact]
    public void TieAndTriplet_ShowOnAfterTheClick_AndASecondClickTakesThemOff()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        var plain = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBeat(BeatAt(screen, 0, 1));
        Assert.True(toolbar.Tie().Success);
        Assert.True(toolbar.IsTied);
        Assert.True(toolbar.Tie().Success);
        Assert.False(toolbar.IsTied);

        screen.Selection.SelectRange(BeatAt(screen, 1, 0), BeatAt(screen, 1, 2));
        Assert.True(toolbar.Triplet().Success);
        Assert.True(toolbar.IsTuplet);
        Assert.True(toolbar.Triplet().Success);
        Assert.False(toolbar.IsTuplet);
        Assert.True(plain.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void Triplet_OnAQuintupletReplacesItInOneStep_AndTheMenuLinesRemoveOnlyTheirOwnKind()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Q\" . :8 3.6 3.6 3.6 3.6 3.6 r r r |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 4));
        Assert.True(toolbar.Tuplet(5).Success, "quintuplet");
        Assert.True(toolbar.IsTupletOf(5));
        Assert.False(toolbar.IsTupletOf(3));
        Assert.Equal("Remove quintuplet", menu.Items(MenuTarget.Note).Single(entry => entry.Label == "Lengths").Children!.Single(line => line.Label.EndsWith("quintuplet", StringComparison.Ordinal)).Label);
        int steps = screen.History.UndoSteps;

        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 2));
        var result = toolbar.Triplet();

        Assert.True(result.Success, result.Message);
        Assert.Equal(steps + 1, screen.History.UndoSteps);
        Assert.True(toolbar.IsTupletOf(3));
        Assert.All(Enumerable.Range(0, 3), beat => Assert.Equal(3, (int)BeatAt(screen, 0, beat).TupletNumerator));
        Assert.True(screen.Undo().Success);
        Assert.True(toolbar.IsTupletOf(5));
    }

    [Fact]
    public void Tie_CopiesTheNoteBeforeOntoTheNoteUnderTheCursor_AndTheCursorStays()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Tie\" . \\track \"G\" :4 2.6 5.6 (7.6 4.5) 0.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.NextBeat();
        var placeBefore = screen.Cursor.Place;

        Assert.True(toolbar.Tie().Success);

        var tied = BeatAt(screen, 0, 1).Notes[0];
        Assert.Equal((1.0, 2.0, true), (tied.String, tied.Fret, tied.IsTieDestination));
        Assert.Equal(placeBefore, screen.Cursor.Place);
        Assert.True(screen.Undo().Success);
        Assert.Equal((1.0, 5.0, false), (BeatAt(screen, 0, 1).Notes[0].String, BeatAt(screen, 0, 1).Notes[0].Fret, BeatAt(screen, 0, 1).Notes[0].IsTieDestination));
    }

    [Fact]
    public void Tie_OnAChordTiesTheNoteOnTheCursorsString_AndRefusesWhenThatStringHasNoNoteBefore()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Tie\" . \\track \"G\" :4 2.6 (5.6 4.5) (7.6 4.5) 0.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();
        var chordNote = BeatAt(screen, 0, 2).Notes.Single(note => note.String == 1);
        screen.Cursor.MoveTo(chordNote.Beat, StaffKind.Tab, 1, (int)chordNote.RealValue);
        var placeBefore = screen.Cursor.Place;

        Assert.True(toolbar.Tie().Success);

        var notes = BeatAt(screen, 0, 2).Notes;
        Assert.Equal([(1.0, 5.0, true), (2.0, 4.0, false)], notes.Select(note => (note.String, note.Fret, note.IsTieDestination)).OrderBy(fact => fact.String));
        Assert.Equal(placeBefore, screen.Cursor.Place);

        // First beat: nothing before to tie to.
        screen.Cursor.FirstItem();
        var refused = toolbar.Tie();
        Assert.False(refused.Success);
        Assert.Equal("There is no note before this one to tie to.", refused.Message);
    }

    [Fact]
    public void Triplet_WithNothingSelected_TakesTheBeatUnderTheCursorAndTheTwoAfterIt()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.NextBar();

        Assert.True(toolbar.Triplet().Success);

        Assert.All(Enumerable.Range(0, 3), beat => Assert.True(BeatAt(screen, 1, beat).TupletNumerator == 3));
    }

    [Fact]
    public void Rest_TurnsTheNoteUnderTheCursorIntoARest()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        Assert.False(toolbar.IsRest);

        Assert.True(toolbar.Rest().Success);

        Assert.Empty(BeatAt(screen, 0, 0).Notes);
    }

    [Fact]
    public void LengthToggle_OnARestUnderTheCursor_ShowsTheLengthTheNextTypedNoteGets()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r.2 0.6 |"), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.NextBeat();
        Assert.Equal(Duration.Quarter, toolbar.Length);

        screen.Selection.SelectBeat(BeatAt(screen, 0, 1));

        Assert.Equal(Duration.Half, toolbar.Length);
    }

    [Fact]
    public void SetLength_TheSelectionFollowsTheChangedBeats()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectRange(BeatAt(screen, 1, 1), BeatAt(screen, 1, 2));

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);

        // Each shortened note leaves an eighth rest after it, so the second note is now the fourth beat.
        Assert.Equal([1, 3], screen.Selection.Items.Where(item => item.Position.Track == 0).Select(item => item.Position.Beat).Distinct());
        Assert.All(screen.Selection.Items, item => Assert.Equal(Duration.Eighth, screen.Score.Tracks[item.Position.Track].Staves[0].Bars[item.Position.Bar].Voices[0].Beats[item.Position.Beat].Duration));
    }

    [Fact]
    public void SetLength_RestsDividedAgain_AreAllSelectedAfterwards()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 r r 0.6 0.6 |"), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 1));

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);

        Assert.Equal([0, 1, 2, 3], screen.Selection.Items.Select(item => item.Position.Beat));
    }

    [Fact]
    public void Rest_WithASelection_TurnsEverySelectedBeatIntoARestOfItsOwnLength()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.SelectRange(BeatAt(screen, 1, 1), BeatAt(screen, 1, 2));

        Assert.True(toolbar.Rest().Success);

        Assert.Equal([1, 0, 0, 1], Enumerable.Range(0, 4).Select(beat => BeatAt(screen, 1, beat).Notes.Count));
        Assert.All(Enumerable.Range(0, 4), beat => Assert.Equal(Duration.Quarter, BeatAt(screen, 1, beat).Duration));
    }

    [Fact]
    public void Status_NamesBarBeatTrackStringFretTypingAndUndoSteps()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();

        var status = toolbar.Status();

        Assert.Equal(new StatusLine("Bar 1 of 2", "Beat 3", "Guitar", "String 6, fret 3", "Typing goes to the tab", "Overwrite mode", "0 undo steps", Voice: "Voice 1", Spoken: "Bar 1, beat 3, string 6, fret 3, quarter note, G"), status);

        screen.Cursor.SwitchStaff();
        screen.Apply(new SetLengthCommand([screen.Cursor.Position!], Duration.Eighth));
        Assert.Equal(("Typing goes to the staff", "1 undo step"), (toolbar.Status().Typing, toolbar.Status().UndoSteps));
    }

    [Fact]
    public void Status_CountsBeatsByTheTimeSignature_SixEightHasTwoDottedQuarterBeats()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Six eight\" . \\ts 6 8 :8 3.6 3.6 3.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var toolbar = new EditorToolbar(screen);
        var beats = new List<string>();

        for (int eighth = 0; eighth < 6; eighth++)
        {
            beats.Add(toolbar.Status().Beat);
            screen.Cursor.NextBeat();
        }

        Assert.Equal(["Beat 1", "Beat 1", "Beat 1", "Beat 2", "Beat 2", "Beat 2"], beats);
    }

    [Fact]
    public void Status_ShowsInsertMode()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);

        screen.Entry.IsInsertMode = true;

        Assert.Equal("Insert mode", toolbar.Status().Mode);
    }

    [Fact]
    public void Triplet_AtTheEndOfTheSong_EntersThreeNewBeatsAsATriplet()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
        int barsBefore = screen.Score.MasterBars.Count;

        var result = toolbar.Triplet();

        Assert.True(result.Success, result.Message);
        Assert.Equal(barsBefore + 1, screen.Score.MasterBars.Count);
        var newBeats = screen.Score.Tracks[0].Staves[0].Bars[barsBefore].Voices[0].Beats;
        Assert.All(newBeats.Take(3), beat => Assert.Equal(3, (int)beat.TupletNumerator));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(barsBefore, screen.Score.MasterBars.Count);
        Assert.True(screen.Redo().Success);
        Assert.Equal(barsBefore + 1, screen.Score.MasterBars.Count);
        var redoneBeats = screen.Score.Tracks[0].Staves[0].Bars[barsBefore].Voices[0].Beats;
        Assert.All(redoneBeats.Take(3), beat => Assert.Equal(3, (int)beat.TupletNumerator));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 3.6 3.6 3.6 3.6 |", Duration.Half, 3)]
    [InlineData("\\title \"T\" . \\ts 2 4 :4 3.6 3.6 |", Duration.Quarter, 3)]
    [InlineData("\\title \"T\" . :4 3.6 3.6 3.6 3.6 |", Duration.Quarter, 4)]
    public void Triplet_AtTheEndOfTheSong_FitsOneBar_AndOneUndoTakesItBack(string song, Duration length, int beats)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        toolbar.SetLength(length);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = toolbar.Triplet();

        Assert.True(result.Success, result.Message);
        var added = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        Assert.All(added.Take(3), beat => Assert.Equal((length, 3, 2), (beat.Duration, (int)beat.TupletNumerator, (int)beat.TupletDenominator)));
        Assert.Equal(beats, added.Count);
        Assert.All(added.Skip(3), beat => Assert.False(beat.HasTuplet));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Triplet_AtTheEndInVoiceTwo_IsWrittenInVoiceTwo()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 3.6 3.6 3.6 |"), "", SongPlace.New, [], []));
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        screen.Cursor.SetVoice(2);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = toolbar.Triplet();

        Assert.True(result.Success, result.Message);
        var added = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[1].Beats;
        Assert.All(added.Take(3), beat => Assert.Equal(3, (int)beat.TupletNumerator));
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => Assert.False(beat.HasTuplet));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Theory]
    [InlineData(Duration.Whole, "A 1/1 triplet does not fit in one bar.")]
    public void Triplet_LongerThanTheBar_IsRefused_AndRedoStaysAsItWas(Duration length, string sentence)
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        toolbar.Triplet();
        screen.Undo();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        toolbar.SetLength(length);
        var before = EditTestHelper.SavedContent(screen.Score);
        int redo = screen.History.RedoSteps;
        string redoText = screen.History.RedoText;

        var result = toolbar.Triplet();

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal((0, redo, redoText), (screen.History.UndoSteps, screen.History.RedoSteps, screen.History.RedoText));
    }

    [Fact]
    public void UnsavedChanges_ShowAfterAnEditAndGoAfterUndo()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        Assert.False(toolbar.HasUnsavedChanges);

        toolbar.SetLength(Duration.Eighth);
        Assert.True(toolbar.HasUnsavedChanges);

        screen.Undo();
        Assert.False(toolbar.HasUnsavedChanges);
    }

    [Fact]
    public void Pointer_OverAnEmptyTabSpot_ShowsAFaintNoteOnTheNearestStringLine()
    {
        var screen = OpenScreen();
        var placed = screen.Placed[0];
        var staff = placed.Line.Staves.First(spot => spot.Kind == StaffKind.Tab && spot.Bar.Index == 0 && spot.Bar.Staff.Track.Index == 0);
        var beat = placed.Line.Beats.First(spot => spot.Kind == StaffKind.Tab && spot.Beat == BeatAt(screen, 0, 0));
        double x = placed.X + ((beat.Box.X + (beat.Box.Width / 2)) * screen.DrawScale);
        double topLineY = placed.Y + (staff.Box.Y * screen.DrawScale);

        var shapes = EditorOverlay.Build(screen, null, (x, topLineY + 2));

        var preview = Assert.Single(shapes, shape => shape.Kind == OverlayKind.HoverNote);
        Assert.InRange(preview.Y + (preview.Height / 2), topLineY - 1, topLineY + 1);
        Assert.DoesNotContain(EditorOverlay.Build(screen, null, null), shape => shape.Kind == OverlayKind.HoverNote);
    }

    [Fact]
    public void Pointer_OverANoteHead_ShowsNoPreview()
    {
        var screen = OpenScreen();
        var placed = screen.Placed[0];
        var note = placed.Line.Notes.First(spot => spot.Kind == StaffKind.Tab);

        double scale = screen.DrawScale;
        var shapes = EditorOverlay.Build(screen, null, (placed.X + ((note.Box.X + (note.Box.Width / 2)) * scale), placed.Y + ((note.Box.Y + (note.Box.Height / 2)) * scale)));

        Assert.DoesNotContain(shapes, shape => shape.Kind == OverlayKind.HoverNote);
    }

    [Fact]
    public void TheSpokenPlace_NamesTheTrackWhenTheCursorComesIntoAnotherOne_AndOnlyThen()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        var overview = new SongOverview(screen);
        overview.Rebuild();
        toolbar.Status();

        Assert.True(overview.Move(OverviewMove.TrackBelow));
        string arrived = toolbar.Status().Spoken;
        Assert.StartsWith("Track 2, Bass, Bar 1, beat 1", arrived);
        Assert.Equal(arrived, toolbar.Status().Spoken);

        screen.Cursor.NextBeat();
        Assert.StartsWith("Bar 1, beat 2", toolbar.Status().Spoken);
    }

    [Fact]
    public void ATrackChangedWhileTheSongPlays_IsSaidAtOnce()
    {
        var screen = OpenScreen();
        var toolbar = new EditorToolbar(screen);
        toolbar.Status();

        screen.Cursor.NextTrack();

        Assert.Equal("Track 2, Bass", toolbar.Status(isPlaying: true).Spoken);
    }

    // Beat 1 has one note (string 1 in alphaTab's count), so only that string of beat 2 has a note before it; beat 3 has both.
    private static EditorScreen OpenChords()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"Tie\" . \\track \"G\" :4 2.6 (5.6 4.5) (7.6 4.5) 0.6 |"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static Note StringNote(EditorScreen screen, int beat, int stringNumber) => BeatAt(screen, 0, beat).Notes.Single(note => (int)note.String == stringNumber);

    private static bool[] Ties(EditorScreen screen, int beat) => [StringNote(screen, beat, 1).IsTieDestination, StringNote(screen, beat, 2).IsTieDestination];

    [Fact]
    public void Tie_OfAClickedNoteOfAChord_TiesThatNoteOnly_AlsoWhenTheOtherStringHasNoNoteBefore()
    {
        var screen = OpenChords();
        var toolbar = new EditorToolbar(screen);
        var plain = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.ClickNote(StringNote(screen, 1, 1));

        var result = toolbar.Tie();

        Assert.True(result.Success, result.Message);
        Assert.Equal([true, false], Ties(screen, 1));
        Assert.True(toolbar.IsTied);
        Assert.True(screen.Undo().Success);
        Assert.Equal(plain, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Tie_OfASecondNoteOfAChord_KeepsTheFirstTied_AndUntieTakesTheChosenOneOnly()
    {
        var screen = OpenChords();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.ClickNote(StringNote(screen, 2, 1));
        Assert.True(toolbar.Tie().Success);
        var oneTied = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.ClickNote(StringNote(screen, 2, 2));
        Assert.False(toolbar.IsTied);

        Assert.True(toolbar.Tie().Success);
        Assert.Equal([true, true], Ties(screen, 2));
        var bothTied = EditTestHelper.SavedContent(screen.Score);

        Assert.True(toolbar.Tie().Success);
        Assert.Equal([true, false], Ties(screen, 2));
        Assert.True(screen.Undo().Success);
        Assert.Equal(bothTied, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal(oneTied, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Tie_OfAWholeSelectedChord_TiesTheRestOfItsNotes_AndTakesAllTiesOffWhenAllAreTied()
    {
        var screen = OpenChords();
        var toolbar = new EditorToolbar(screen);
        screen.Selection.ClickNote(StringNote(screen, 2, 1));
        Assert.True(toolbar.Tie().Success);
        screen.Selection.SelectBeat(BeatAt(screen, 0, 2));
        Assert.False(toolbar.IsTied);

        Assert.True(toolbar.Tie().Success);
        Assert.Equal([true, true], Ties(screen, 2));
        Assert.True(toolbar.IsTied);
        Assert.True(toolbar.Tie().Success);
        Assert.Equal([false, false], Ties(screen, 2));
    }

    [Fact]
    public void Tie_WithTheCursorOnAChordNote_IsLitForThatNoteOnly()
    {
        var screen = OpenChords();
        var toolbar = new EditorToolbar(screen);
        screen.Cursor.MoveTo(BeatAt(screen, 0, 2), StaffKind.Tab, 1, null);
        Assert.True(toolbar.Tie().Success);
        Assert.True(toolbar.IsTied);

        screen.Cursor.MoveTo(BeatAt(screen, 0, 2), StaffKind.Tab, 2, null);

        Assert.False(toolbar.IsTied);
        Assert.True(toolbar.Tie().Success);
        Assert.Equal([true, true], Ties(screen, 2));
    }

    private static EditorToolbar ToolbarOn(string alphaTex, out EditorScreen screen)
    {
        screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return new EditorToolbar(screen);
    }

    [Theory]
    [InlineData(7, 4, 16, 1, 2)]
    [InlineData(9, 8, 16, 1, 3)]
    [InlineData(11, 8, 16, 1, 3)]
    [InlineData(13, 8, 16, 1, 3)]
    [InlineData(7, 4, 16, 2, 3)]
    [InlineData(3, 2, 8, 1, 2)]
    public void Status_NamesTheBeatOfTheNoteAfterATupletGroupAsItIsWritten(int notes, int inTimeOf, int length, int groups, int beat)
    {
        string tuplets = string.Join(' ', Enumerable.Repeat($"3.6.{length}{{tu {notes} {inTimeOf}}}", notes * groups));
        var toolbar = ToolbarOn($"\\title \"Tuplets\" . {tuplets} 5.6.4 |", out var screen);
        for (int step = 0; step < notes * groups; step++)
        {
            screen.Cursor.NextBeat();
        }

        var status = toolbar.Status();

        Assert.Equal($"Beat {beat}", status.Beat);
        Assert.Contains($"beat {beat},", status.Spoken);
    }

    [Fact]
    public void Status_CountsTheBeatsOfAPickupAsTheEndOfABar()
    {
        var toolbar = ToolbarOn("\\title \"Pickup\" . \\ac :8 3.6 3.6 3.6 | :4 3.6 3.6 3.6 3.6 |", out var screen);
        var beats = new List<string>();

        for (int note = 0; note < 3; note++)
        {
            beats.Add(toolbar.Status().Beat);
            screen.Cursor.NextBeat();
        }

        Assert.Equal(["Beat 3", "Beat 4", "Beat 4"], beats);
    }

    // ----- One chosen note of a chord stays the only chosen one after a length change (R16-T05-002) -----

    // A C chord on strings 3, 4 and 5 in every beat of bar 1 (strings as alphaTab numbers them on the note).
    private const string Chords = "\\title \"T\" . :4 (0.3 2.4 3.5) (0.3 2.4 3.5) (0.3 2.4 3.5) r | r r r r";

    private static (EditorScreen Screen, EditorToolbar Toolbar, int String) OpenWithOneNoteChosen(string alphaTex = Chords, int beat = 0)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var note = BeatAt(screen, 0, beat).Notes[1];
        screen.Selection.SelectNote(note);
        return (screen, new EditorToolbar(screen), (int)note.String);
    }

    private static void AssertOnlyThatStringIsChosen(EditorScreen screen, int chosenString, int places)
    {
        Assert.Equal(places, screen.Selection.Items.Count);
        Assert.All(screen.Selection.Items, item => Assert.Equal(chosenString, item.NoteKey));
    }

    [Theory]
    [InlineData("shorter", 1)]
    [InlineData("dot", 1)]
    [InlineData("triplet", 3)]
    [InlineData("split", 2)]
    [InlineData("tie", 1)]
    [InlineData("shorten by", 1)]
    public void ALengthTool_KeepsOnlyTheChosenNote(string tool, int places)
    {
        var (screen, toolbar, chosenString) = OpenWithOneNoteChosen(beat: tool == "tie" ? 1 : 0);
        if (tool == "dot")
        {
            Assert.True(toolbar.SetLength(Duration.Eighth).Success);
        }

        if (tool == "triplet")
        {
            // A triplet takes three beats, so the same note is chosen in each.
            screen.Selection.SelectNotes([BeatAt(screen, 0, 1).Notes[1], BeatAt(screen, 0, 2).Notes[1]], add: true);
        }

        var result = tool switch
        {
            "shorter" => toolbar.SetLength(Duration.Eighth),
            "dot" => toolbar.ToggleDot(),
            "triplet" => toolbar.Triplet(),
            "split" => toolbar.Split(),
            "tie" => toolbar.Tie(),
            _ => LengthByTool.RunShorten(screen, ToolValues.Defaults(LengthByTool.ShortenFields)),
        };

        Assert.True(result.Success, result.Message);
        AssertOnlyThatStringIsChosen(screen, chosenString, places);
        AssertDeleteLeavesTheOtherNotes(screen, toolbar, chosenString);
    }

    private static void AssertDeleteLeavesTheOtherNotes(EditorScreen screen, EditorToolbar toolbar, int chosenString)
    {
        var positions = screen.Selection.Items.Select(item => item.Position).ToList();

        Assert.True(new EditorKeyActions(screen, toolbar).Do(EditorAction.Delete).Success);

        Assert.All(positions, position =>
        {
            var notes = screen.Score.Tracks[0].Staves[0].Bars[position.Bar].Voices[0].Beats[position.Beat].Notes;
            Assert.Equal(2, notes.Count);
            Assert.DoesNotContain(notes, note => (int)note.String == chosenString);
        });
    }

    [Fact]
    public void LongerWithAPushOverTheBarLine_KeepsTheChosenNoteInBothPieces_AndDeleteLeavesTheOtherNotes()
    {
        var (screen, toolbar, chosenString) = OpenWithOneNoteChosen("\\title \"T\" . :4 r r r (0.3 2.4 3.5) | r r r r", beat: 3);

        var result = toolbar.SetLength(Duration.Half);

        Assert.True(result.Success, result.Message);
        AssertOnlyThatStringIsChosen(screen, chosenString, 2);
        new EditorKeyActions(screen, toolbar).Do(EditorAction.Delete);
        Assert.Equal([2, 2], screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.Notes.Count > 0).Select(beat => beat.Notes.Count));
    }

    [Fact]
    public void OneChosenNoteInEachOfTwoChords_StaysChosenInBoth()
    {
        var (screen, toolbar, chosenString) = OpenWithOneNoteChosen();
        screen.Selection.SelectNotes([BeatAt(screen, 0, 1).Notes[1]], add: true);

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);

        AssertOnlyThatStringIsChosen(screen, chosenString, 2);
    }

    [Fact]
    public void ARestMadeOfAChordWithOneChosenNote_SelectsTheWholeBeat()
    {
        var (screen, toolbar, _) = OpenWithOneNoteChosen();

        Assert.True(toolbar.Rest().Success);

        Assert.True(Assert.Single(screen.Selection.Items).IsWholeBeat);
    }

    [Fact]
    public void OneChosenDrumOfABeat_StaysTheOnlyChosenOne()
    {
        var (screen, toolbar, _) = OpenWithOneNoteChosen("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 (36 38 42) r r r");
        int drum = (int)BeatAt(screen, 0, 0).Notes[1].RealValue;
        screen.Selection.SelectNote(BeatAt(screen, 0, 0).Notes[1]);

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);

        Assert.Equal(drum, Assert.Single(screen.Selection.Items).NoteKey);
    }

    private static EditorScreen Screen(string song)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static List<Beat> Chosen(EditorScreen screen) =>
        [.. screen.Selection.Items.Select(item => item.Position).Distinct().Select(position => Selection.Find(screen.Score, position)!)];

    [Fact]
    public void Tuplet_NineInEightToTriplets_KeepsExactlyTheChangedNotesChosen()
    {
        string nine = string.Concat(Enumerable.Repeat("3.6{tu 9} ", 9));
        var screen = Screen("\\title \"N\" . :16 " + nine + "r.2 |");
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 8));

        var result = new EditorToolbar(screen).Triplet();

        Assert.True(result.Success, result.Message);
        var chosen = Chosen(screen);
        Assert.Equal(9, chosen.Count);
        Assert.All(chosen, beat => Assert.True(beat.Notes.Count == 1 && beat.TupletNumerator == 3));
        Assert.Equal(1, screen.History.UndoSteps);
        // What is chosen is what the next key changes: no note of the tuplet is left after Rest.
        Assert.True(new EditorToolbar(screen).Rest().Success);
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.Empty(beat.Notes));
    }

    [Fact]
    public void Tuplet_TwoSextupletsAcrossABarLine_BecomeTriplets_AndAllTwelveStayChosen()
    {
        string sextuplet = string.Concat(Enumerable.Repeat("3.6{tu 6} ", 6));
        var screen = Screen("\\title \"S\" . :4 r r r :16 " + sextuplet + "| " + sextuplet + ":4 r r r |");
        screen.Selection.SelectRange(BeatAt(screen, 0, 3), BeatAt(screen, 1, 5));

        var result = new EditorToolbar(screen).Triplet();

        Assert.True(result.Success, result.Message);
        Assert.Equal(12, Chosen(screen).Count);
        Assert.All(Chosen(screen), beat => Assert.True(beat.Notes.Count == 1 && beat.TupletNumerator == 3));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Tuplet_ThreeDupletsInAFullNineEightBar_BecomeTwoTripletsAndRests()
    {
        string duplets = string.Concat(Enumerable.Repeat("3.6{tu (2 3)} ", 6));
        var screen = Screen("\\title \"D\" . \\ts 9 8 :8 " + duplets + "| 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 0.6 |");
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectRange(BeatAt(screen, 0, 0), BeatAt(screen, 0, 5));

        var result = new EditorToolbar(screen).Triplet();

        Assert.True(result.Success, result.Message);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.All(beats.Take(6), beat => Assert.Equal(3, (int)beat.TupletNumerator));
        var rests = beats.Skip(6).ToList();
        Assert.All(rests, rest => Assert.Empty(rest.Notes));
        Assert.Equal(2400, rests.Sum(rest => rest.PlaybackDuration));
        Assert.Equal(9, screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.Count);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    private static EditorScreen OpenAt(string bars, int beat)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + bars), "", SongPlace.New, [], []));
        for (int step = 0; step < beat; step++)
        {
            screen.Cursor.NextBeat();
        }

        return screen;
    }

    private static string Written(EditorScreen screen, int bar) =>
        string.Join(" ", screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats
            .Select(beat => $"{(beat.Notes.Count == 0 ? "r" : "n")}{(int)beat.Duration}{new string('.', (int)beat.Dots)}{(beat.Notes.Any(note => note.IsTieDestination) ? "~" : "")}"));

    [Theory]
    [InlineData("fret")]
    [InlineData("letter")]
    [InlineData("played key")]
    public void ADotChosenOnARest_StaysForTheTypedNote_WithOneUndo(string how)
    {
        var screen = OpenAt("r.1 | r.1 |", 0);
        var toolbar = new EditorToolbar(screen);
        Assert.True(toolbar.SetLength(Duration.Quarter).Success);
        Assert.True(toolbar.ToggleDot().Success);
        Assert.True(toolbar.HasDot);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = how switch
        {
            "fret" => screen.Entry.TypeFret(5),
            "letter" => screen.Entry.TypeLetter('A'),
            _ => screen.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, [new PlayedKey(47, 90)])),
        };

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("n4. ", Written(screen, 0), StringComparison.Ordinal);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ADotTheRestHasFromFillingTheBar_LightsNothing_AndTheNoteIsPlain()
    {
        var screen = OpenAt("r.1 | r.1 |", 0);
        var toolbar = new EditorToolbar(screen);
        Assert.True(toolbar.SetLength(Duration.Quarter).Success);
        Assert.True(screen.Entry.TypeFret(5).Success);

        screen.Cursor.NextBeat();
        Assert.False(toolbar.HasDot);
        Assert.True(screen.Entry.TypeFret(7).Success);

        Assert.StartsWith("n4 n4 ", Written(screen, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void ALengthButton_TakesTheChosenDotBack()
    {
        var screen = OpenAt("r.1 | r.1 |", 0);
        var toolbar = new EditorToolbar(screen);
        Assert.True(toolbar.SetLength(Duration.Quarter).Success);
        Assert.True(toolbar.ToggleDot().Success);

        Assert.True(toolbar.SetLength(Duration.Eighth).Success);
        Assert.False(toolbar.HasDot);
        Assert.True(screen.Entry.TypeFret(5).Success);

        Assert.StartsWith("n8 ", Written(screen, 0), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "n4", "n8~")]
    [InlineData(2, "n4", "n8.~")]
    public void ADotWithNoRoomInTheBar_IsChosenWithoutAChange_AndTheNoteIsHeldOverTheBarLine(int dots, string last, string held)
    {
        var screen = OpenAt("3.6 3.6 3.6 r | r.1 |", 3);
        var toolbar = new EditorToolbar(screen);
        var before = EditTestHelper.SavedContent(screen.Score);

        var chosen = dots == 1 ? toolbar.ToggleDot() : toolbar.ToggleDoubleDot();

        Assert.True(chosen.Success, chosen.Message);
        Assert.Equal($"The next note is a {(dots == 1 ? "dotted" : "double dotted")} 1/4 note.", chosen.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        var typed = screen.Entry.TypeFret(5);

        Assert.True(typed.Success, typed.Message);
        Assert.EndsWith(" " + last, Written(screen, 0), StringComparison.Ordinal);
        Assert.StartsWith(held, Written(screen, 1), StringComparison.Ordinal);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TheSameDotButtonAgain_TakesTheChoiceBack_WithoutAChange()
    {
        var screen = OpenAt("3.6 r 3.6 3.6 |", 1);
        var toolbar = new EditorToolbar(screen);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(toolbar.ToggleDot().Success);
        Assert.True(toolbar.HasDot);

        var back = toolbar.ToggleDot();

        Assert.Equal("The next note is a 1/4 note.", back.Message);
        Assert.False(toolbar.HasDot);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ADotAtTheEndOfTheSong_IsChosenForTheNoteInTheNewBar()
    {
        var screen = OpenAt("3.6 3.6 3.6 3.6 |", 4);
        var toolbar = new EditorToolbar(screen);
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.True(toolbar.ToggleDot().Success);
        Assert.True(toolbar.HasDot);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(screen.Entry.TypeFret(5).Success);

        Assert.StartsWith("n4. ", Written(screen, 1), StringComparison.Ordinal);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void InInsertMode_TheInsertedNoteHasTheChosenDot()
    {
        var screen = OpenAt("3.6 r 3.6 3.6 |", 1);
        var toolbar = new EditorToolbar(screen);
        screen.Entry.IsInsertMode = true;
        Assert.True(toolbar.ToggleDot().Success);

        var result = screen.Entry.TypeFret(5);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("n4 n4. r4", Written(screen, 0), StringComparison.Ordinal);
    }

    [Fact]
    public void LongerNoteKey_OnTheLastRestOfABar_ChoosesTheLengthAndKeepsTheRest()
    {
        var screen = OpenAt("3.6 3.6 3.6 r | r.1 |", 3);
        var toolbar = new EditorToolbar(screen);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = new EditorKeyActions(screen, toolbar).Do(EditorAction.LongerNote);

        Assert.True(result.Success, result.Message);
        Assert.Equal("The next note is a 1/2 note. The rest keeps its length.", result.Message);
        Assert.Equal(Duration.Half, toolbar.Length);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ALongerLength_OnASelectedRestWithoutRoom_IsStillRefused()
    {
        var screen = OpenAt("3.6 3.6 3.6 r | r.1 |", 3);
        screen.Selection.Combine(screen.Score, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 3), null)], SelectionCombine.Add);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = new EditorToolbar(screen).SetLength(Duration.Half);

        Assert.False(result.Success);
        Assert.Equal("Bar 1 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ALongerLength_OnARestInTheMiddleOfABar_TakesTheRestAfterIt()
    {
        var screen = OpenAt("3.6 r r 3.6 |", 1);

        var result = new EditorToolbar(screen).SetLength(Duration.Half);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
