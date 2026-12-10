using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

public class PaneEntryTests
{
    private const string Rests = "\\title \"T\" . \\track \"G\" :4 r r r r | 0.6 r r r |";
    private const string Piano = "\\title \"T\" . \\track \"Piano\" \\instrument piano :4 C4 r r r |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";
    private const int Lowest = 1;
    private const int Highest = 6;

    private static EditorScreen Open(string song = Rests) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    /// <summary>The beat's notes as (string, fret, sounding pitch), lowest string first.</summary>
    private static (int String, int Fret, int Pitch)[] NotesOf(EditorScreen screen, int bar, int beat) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.OrderBy(note => note.String).Select(note => ((int)note.String, (int)note.Fret, (int)note.RealValue))];

    [Fact]
    public void AClickOnAnEmptySpot_EntersTheFretAsTypingDoes_AndTheCursorStaysOnTheBeat()
    {
        var typed = Open();
        typed.Cursor.StringUp();
        typed.Entry.TypeFret(5);
        var clicked = Open();

        var result = PaneEntry.ToggleSpot(clicked, new FretSpot(2, 5));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(2, 5, 50)], NotesOf(clicked, 0, 0));
        Assert.Equal(EditTestHelper.NoteFacts(typed.Score), EditTestHelper.NoteFacts(clicked.Score));
        Assert.Equal(typed.History.UndoSteps, clicked.History.UndoSteps);
        Assert.Equal((0, 0), (clicked.Cursor.Bar, clicked.Cursor.Beat));
    }

    [Fact]
    public void ASecondClickOnTheSameSpot_RemovesTheNote_ThePlaceBecomesARestOfTheSameLength()
    {
        var screen = Open();
        var empty = EditTestHelper.SavedContent(screen.Score);
        var spot = new FretSpot(3, 12);

        PaneEntry.ToggleSpot(screen, spot);
        Assert.Equal([(3, 12, 62)], NotesOf(screen, 0, 0));
        var removed = PaneEntry.ToggleSpot(screen, spot);

        Assert.True(removed.Success, removed.Message);
        Assert.Empty(NotesOf(screen, 0, 0));
        Assert.Equal(Duration.Quarter, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal([(3, 12, 62)], NotesOf(screen, 0, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(empty, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ClicksOnOtherStrings_BuildAChord_AndAClickOnAnotherFretOfAStringMovesItsNote()
    {
        var screen = Open();

        PaneEntry.ToggleSpot(screen, new FretSpot(Lowest, 3));
        PaneEntry.ToggleSpot(screen, new FretSpot(Highest, 0));
        Assert.Equal([(1, 3, 43), (6, 0, 64)], NotesOf(screen, 0, 0));

        var moved = PaneEntry.ToggleSpot(screen, new FretSpot(Lowest, 5));

        Assert.True(moved.Success, moved.Message);
        Assert.Equal([(1, 5, 45), (6, 0, 64)], NotesOf(screen, 0, 0));
        Assert.Equal(3, screen.History.UndoSteps);
    }

    [Fact]
    public void AClickInTheSongsLastBar_PastTheEnd_AddsABarAndTheNote_InOneUndoStep()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var result = PaneEntry.ToggleSpot(screen, new FretSpot(Highest, 2));

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Equal([(6, 2, 66)], NotesOf(screen, 2, 0));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AClick_EndsTheSelection_AndAClickThatCannotBeDoneChangesNothing()
    {
        var screen = Open();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        var before = EditTestHelper.SavedContent(screen.Score);

        var refused = PaneEntry.ToggleSpot(screen, new FretSpot(7, 0));

        Assert.False(refused.Success);
        Assert.Equal("This track has no such string.", refused.Message);
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AKeyboardClick_EntersThePitchOnAFreeString_ASecondClickRemovesIt_UndoRestoresTheSong()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var added = PaneEntry.TogglePitch(screen, 64);

        Assert.True(added.Success, added.Message);
        var notes = NotesOf(screen, 0, 0);
        Assert.Single(notes);
        Assert.Equal(64, notes[0].Pitch);
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(PaneEntry.TogglePitch(screen, 64).Success);
        Assert.Empty(NotesOf(screen, 0, 0));
        Assert.Equal(2, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AKeyboardClick_AddsToTheChordOfTheBeat_AndRefusesAPitchNoStringCanPlay()
    {
        var screen = Open();
        PaneEntry.TogglePitch(screen, 52);
        PaneEntry.TogglePitch(screen, 64);

        Assert.Equal([52, 64], NotesOf(screen, 0, 0).Select(note => note.Pitch).Order());

        var refused = PaneEntry.TogglePitch(screen, 20);

        Assert.False(refused.Success);
        Assert.Equal($"The note {NoteNames.ToName(20)} cannot be played on a free string of this track.", refused.Message);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void AKeyboardClick_OnADrumTrack_PointsToThePercussionPane_AndChangesNothing()
    {
        var screen = Open(Drums);

        var result = PaneEntry.TogglePitch(screen, 40);

        Assert.False(result.Success);
        Assert.Equal("This is a drum track: choose the drum with Up and Down and press a number key, or click it in the Percussion pane.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AKeyboardClick_OnAPianoTrack_AddsThePitchToTheBeat_ASecondClickRemovesIt_AndTheSongReopensTheSame()
    {
        var screen = Open(Piano);
        var before = EditTestHelper.SavedContent(screen.Score);
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        Assert.True(PaneEntry.TogglePitch(screen, 64).Success);
        Assert.True(PaneEntry.TogglePitch(screen, 67).Success);

        Assert.Equal([60, 64, 67], beat.Notes.Select(note => (int)note.RealValue).Order());
        var reopened = TestSongs.RoundTrip(screen.Score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal([60, 64, 67], reopened.Notes.Select(note => (int)note.RealValue).Order());
        Assert.True(PaneEntry.TogglePitch(screen, 64).Success);
        Assert.Equal([60, 67], beat.Notes.Select(note => (int)note.RealValue).Order());
        while (screen.History.UndoSteps > 0)
        {
            Assert.True(screen.Undo().Success);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
