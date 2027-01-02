using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Click rules on the music: single chord notes stay single, a click on a rest selects it, Ctrl takes one note out of a whole chord.</summary>
public class EditorClickTests
{
    private const string ChordAndRest = "\\title \"Clicks\" . :4 (0.6 2.5 2.4) r 3.6 5.6 |";
    // alphaTab counts strings from the lowest: the chord (0.6 2.5 2.4) is on strings 1, 2 and 3.
    private const int ChordString = 2;
    private const double TinyMovePixels = 6;
    private const double LowerClickUnits = 16;

    private static EditorScreen DrawnScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(ChordAndRest), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static (double X, double Y) Centre(EditorScreen screen, PlacedLine placed, SpotBox box) =>
        (placed.X + ((box.X + (box.Width / 2)) * screen.DrawScale), placed.Y + ((box.Y + (box.Height / 2)) * screen.DrawScale));

    private static (double X, double Y) TabNote(EditorScreen screen, int beat, int stringNumber)
    {
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Note.Beat.Index == beat && (int)item.spot.Note.String == stringNumber);
        return Centre(screen, placed, spot.Box);
    }

    private static (double X, double Y) TabBeat(EditorScreen screen, int beat)
    {
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Beats.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Beat.Index == beat);
        return Centre(screen, placed, spot.Box);
    }

    private static List<(int Beat, int? Key)> Selected(EditorScreen screen) =>
        screen.Selection.Items.Select(item => (item.Position.Beat, item.NoteKey)).OrderBy(item => item.Beat).ThenBy(item => item.NoteKey).ToList();

    [Fact]
    public void TheSecondPressOfADoubleClick_KeepsTheSingleChordNote()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNote(screen, 0, ChordString);

        mouse.Press(note.X, note.Y, false, false);
        mouse.Release();
        mouse.Press(note.X, note.Y, false, false, isRepeat: true);

        Assert.Equal([(0, (int?)ChordString)], Selected(screen));
    }

    [Fact]
    public void ATinyDragInsideTheBeat_KeepsTheSingleNote_ADragToAnotherBeatSelectsTheRange()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNote(screen, 0, ChordString);

        mouse.Press(note.X, note.Y, false, false);
        mouse.Drag(note.X + TinyMovePixels, note.Y);
        Assert.Equal([(0, (int?)ChordString)], Selected(screen));

        var later = TabNote(screen, 2, 1);
        mouse.Drag(later.X, later.Y);
        Assert.Equal([0, 1, 2], Selected(screen).Select(item => item.Beat).Distinct());
    }

    [Fact]
    public void AClickJustBesideANoteHead_StillTakesTheNote_OnTheStaffAndTheTab()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        foreach (var kind in new[] { StaffKind.Standard, StaffKind.Tab })
        {
            var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
                .First(item => item.spot.Kind == kind && item.spot.Note.Beat.Index == 2);
            double besideX = placed.X + ((spot.Box.X + spot.Box.Width) * screen.DrawScale) + 2;
            double middleY = placed.Y + ((spot.Box.Y + (spot.Box.Height / 2)) * screen.DrawScale);

            mouse.Press(besideX, middleY, false, false);
            mouse.Release();

            Assert.Equal([(2, (int?)1)], Selected(screen));
            screen.Selection.Clear();
        }
    }

    [Fact]
    public void ASelectedNote_IsMarkedApartFromAWholeSelectedBeat()
    {
        var screen = DrawnScreen();
        var chord = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

        screen.Selection.SelectNote(chord.Notes[1]);
        var noteShapes = EditorOverlay.Build(screen);
        screen.Selection.SelectBeat(chord);
        var beatShapes = EditorOverlay.Build(screen);

        // The note is drawn on the staff and in the tab.
        Assert.Equal(2, noteShapes.Count(shape => shape.Kind == OverlayKind.SelectedNote));
        Assert.DoesNotContain(noteShapes, shape => shape.Kind == OverlayKind.Selected);
        Assert.Contains(beatShapes, shape => shape.Kind == OverlayKind.Selected);
        Assert.DoesNotContain(beatShapes, shape => shape.Kind == OverlayKind.SelectedNote);
    }

    [Fact]
    public void AClickOnARest_SelectsTheRest()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var rest = TabBeat(screen, 1);

        mouse.Press(rest.X, rest.Y, false, false);

        Assert.Equal([(1, (int?)null)], Selected(screen));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickOnAnEmptyPlaceOfTheStaff_PutsTheCursorOnThatLineOrSpace_AndNeverAddsANote(bool isInsertMode)
    {
        var screen = DrawnScreen();
        screen.Entry.IsInsertMode = isInsertMode;
        var mouse = new EditorMouse(screen);
        var (placed, staffSpot) = screen.Placed.SelectMany(placed => placed.Line.Staves.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Standard);
        var rest = screen.Placed.SelectMany(placed => placed.Line.Beats).First(spot => spot.Kind == StaffKind.Standard && spot.Beat.Index == 1);
        double x = placed.X + ((rest.Box.X + (rest.Box.Width / 2)) * screen.DrawScale);
        double topLineY = placed.Y + (staffSpot.Box.Y * screen.DrawScale);
        var before = EditTestHelper.SavedContent(screen.Score);

        mouse.Press(x, topLineY, false, false);
        mouse.Release();
        int topLinePitch = screen.Cursor.Pitch;
        mouse.Press(x, topLineY + (screen.DrawScale * LowerClickUnits), false, false);
        mouse.Release();

        Assert.Equal(StaffKind.Standard, screen.Cursor.Kind);
        Assert.True(screen.Cursor.Pitch < topLinePitch, "A click lower on the staff must put the cursor on a lower pitch.");
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void CtrlClickOnANoteOfAWholeSelectedChord_LeavesTheOtherNotesSelected()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        screen.Selection.SelectBeat(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        var note = TabNote(screen, 0, ChordString);

        mouse.Press(note.X, note.Y, true, false);

        Assert.Equal([(0, (int?)1), (0, (int?)3)], Selected(screen));
    }

    [Fact]
    public void IsPressed_IsTrueFromThePressToTheRelease()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNote(screen, 0, ChordString);
        Assert.False(mouse.IsPressed);

        mouse.Press(note.X, note.Y, false, false);
        Assert.True(mouse.IsPressed);
        mouse.Release();
        Assert.False(mouse.IsPressed);
        mouse.Release();

        Assert.False(mouse.IsPressed);
    }
    [Fact]
    public void CtrlClickWithASmallMove_KeepsTheAddedNote()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNote(screen, 0, ChordString);

        // Beside the middle of the head, so a box this small would not hold the note.
        mouse.Press(note.X + 3, note.Y, add: true, box: false);
        mouse.Drag(note.X + 5, note.Y + 2);
        mouse.Release();

        Assert.Equal([(0, (int?)ChordString)], Selected(screen));
    }

    // ----- A selection box while the score scrolls -----

    private const int LongSongBars = 40;
    private const double BesideNotePixels = 3;

    private static EditorScreen LongScreen()
    {
        var song = TestSongs.FromAlphaTex(string.Concat(Enumerable.Repeat(":4 1.6 2.6 3.6 4.6 | ", LongSongBars)));
        var screen = new EditorScreen(new EditorSong(song, "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static (double X, double Y) TabNoteIn(EditorScreen screen, int bar, int beat, double beside)
    {
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Note.Beat.Voice.Bar.Index == bar && item.spot.Note.Beat.Index == beat);
        var (x, y) = Centre(screen, placed, spot.Box);
        return (x + beside, y + beside);
    }

    private static int FirstBarOfLine(EditorScreen screen, int line) => screen.Placed[line].Line.FirstBar;

    private static List<(int Bar, int Beat)> SelectedPlaces(EditorScreen screen) =>
        screen.Selection.Items.Select(item => (item.Position.Bar, item.Position.Beat)).Distinct().Order().ToList();

    private static void Scroll(EditorScreen screen, EditorMouse mouse, int lines)
    {
        screen.ScrollLines(lines);
        screen.Draw().Dispose();
        mouse.FollowLines();
    }

    [Theory]
    [InlineData(SelectionMode.New)]
    [InlineData(SelectionMode.Subtract)]
    public void ABoxOverTwoLines_AfterOneLineScrolledDown_KeepsWhatItTook(SelectionMode mode)
    {
        var screen = LongScreen();
        var mouse = new EditorMouse(screen);
        screen.Selection.SelectNotes(screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes));
        screen.Selection.Mode = mode;
        int secondLine = FirstBarOfLine(screen, 1);
        var from = TabNoteIn(screen, 0, 1, -BesideNotePixels);
        var to = TabNoteIn(screen, secondLine, 2, BesideNotePixels);
        mouse.Press(from.X, from.Y, false, true);
        mouse.Drag(to.X, to.Y);
        var taken = SelectedPlaces(screen);

        Scroll(screen, mouse, 1);
        var end = TabNoteIn(screen, secondLine, 2, BesideNotePixels);
        mouse.Drag(end.X + 1, end.Y);

        Assert.Equal(taken, SelectedPlaces(screen));
        Assert.Equal(mode == SelectionMode.New, taken.Contains((0, 1)));
    }

    [Fact]
    public void ABoxDrawnUpwards_AfterOneLineScrolledUp_KeepsWhatItTook()
    {
        var screen = LongScreen();
        var mouse = new EditorMouse(screen);
        screen.ScrollLines(1);
        screen.Draw().Dispose();
        int upperLine = FirstBarOfLine(screen, 0);
        var from = TabNoteIn(screen, FirstBarOfLine(screen, 1), 2, BesideNotePixels);
        var to = TabNoteIn(screen, upperLine, 1, -BesideNotePixels);
        mouse.Press(from.X, from.Y, false, true);
        mouse.Drag(to.X, to.Y);
        var taken = SelectedPlaces(screen);

        Scroll(screen, mouse, -1);
        var end = TabNoteIn(screen, upperLine, 1, -BesideNotePixels);
        mouse.Drag(end.X - 1, end.Y);

        Assert.Equal(taken, SelectedPlaces(screen));
        Assert.Contains((upperLine, 1), taken);
    }

    [Fact]
    public void ABoxScrolledPastAllItsLines_KeepsWhatItTook_AndBeginsAtTheTopEdge()
    {
        var screen = LongScreen();
        var mouse = new EditorMouse(screen);
        var from = TabNoteIn(screen, 0, 1, -BesideNotePixels);
        var to = TabNoteIn(screen, 0, 3, BesideNotePixels);
        mouse.Press(from.X, from.Y, false, true);
        mouse.Drag(to.X, to.Y);

        Scroll(screen, mouse, 6);
        var end = TabNoteIn(screen, FirstBarOfLine(screen, 0), 2, BesideNotePixels);
        mouse.Drag(end.X, end.Y);

        Assert.Equal(0, mouse.DragBox!.Value.Y);
        Assert.Contains((0, 1), SelectedPlaces(screen));
        Assert.Contains((0, 3), SelectedPlaces(screen));
    }

    [Fact]
    public void WithoutABox_ScrollingLeavesTheChoiceAlone()
    {
        var screen = LongScreen();
        var mouse = new EditorMouse(screen);
        var note = TabNoteIn(screen, 0, 1, 0);
        mouse.Press(note.X, note.Y, false, false);
        mouse.Release();

        Scroll(screen, mouse, 1);

        Assert.Equal([(0, 1)], SelectedPlaces(screen));
    }

    [Fact]
    public void Cancel_GivesBackTheChoiceFromBeforeThePress_EvenAfterAScroll_AndEndsTheDrag()
    {
        var screen = LongScreen();
        var mouse = new EditorMouse(screen);
        var chosen = TabNoteIn(screen, 0, 0, 0);
        mouse.Press(chosen.X, chosen.Y, false, false);
        mouse.Release();
        var anchor = screen.Selection.Anchor;
        Assert.False(mouse.Cancel());
        var from = TabNoteIn(screen, 0, 2, -BesideNotePixels);
        var to = TabNoteIn(screen, 0, 3, BesideNotePixels);
        mouse.Press(from.X, from.Y, false, true);
        mouse.Drag(to.X, to.Y);
        Scroll(screen, mouse, 1);
        mouse.Drag(to.X + 1, to.Y);

        Assert.True(mouse.Cancel());
        mouse.Drag(to.X + TinyMovePixels, to.Y);

        Assert.Equal([(0, 0)], SelectedPlaces(screen));
        Assert.Equal(anchor, screen.Selection.Anchor);
        Assert.Null(mouse.DragBox);

        // The next box replaces the choice as usual.
        Scroll(screen, mouse, -1);
        mouse.Press(from.X, from.Y, false, true);
        mouse.Drag(to.X, to.Y);
        Assert.Equal([(0, 2), (0, 3)], SelectedPlaces(screen));
    }

    [Fact]
    public void TheWindow_FollowsTheLinesAfterADrawing_AsksForEscFirst_AndDoesNotZoomUnderADrag()
    {
        string viewModel = AppSource.File("ViewModels", "EditorViewModel.cs");
        string view = AppSource.File("EditorView.xaml.cs");

        Assert.Contains("mouse?.FollowLines();", AppSource.Method(viewModel, "private void ShowFrame()"));
        Assert.Contains("else if (!MusicArea.IsMouseCaptured)", AppSource.Method(view, "private void OnMusicWheel("));
        Assert.Contains("eventArgs.Key == Key.Escape && (CancelScoreDrag()", AppSource.Method(view, "private void OnEditorKeyDown("));
        Assert.Contains("Model?.CancelClick()", AppSource.Method(view, "private bool CancelScoreDrag()"));
    }
}
