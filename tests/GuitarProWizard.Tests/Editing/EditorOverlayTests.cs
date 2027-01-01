using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EditorOverlayTests
{
    private const int AreaWidth = 1100;
    private const int AreaHeight = 700;

    // A guitar and a bass; the first guitar bar has only 3 of its 4 quarter notes.
    private const string Band =
        "\\title \"Overlay\" . \\track \"Guitar\" :4 3.6 3.6 3.6 | :8 3.6 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | :8 0.6 2.5 2.4 3.5 5.3 7.2 5.3 3.5 | :8 3.6 3.6 2.5 0.4 2.4 3.5 5.3 7.2 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 |";

    private static EditorScreen DrawnScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Band), "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static List<(PlacedLine Line, NoteSpot Spot)> NoteSpots(EditorScreen screen) =>
        screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot))).ToList();

    /// <summary>The note head's centre in the window's pixels; the screens here draw at 100 % on a 1x screen, so a drawing unit is <see cref="EditorSheet.BaseScale"/> pixels.</summary>
    private static (double X, double Y) Centre((PlacedLine Line, NoteSpot Spot) note) =>
        (note.Line.X + ((note.Spot.Box.X + (note.Spot.Box.Width / 2)) * EditorSheet.BaseScale),
         note.Line.Y + ((note.Spot.Box.Y + (note.Spot.Box.Height / 2)) * EditorSheet.BaseScale));

    private static (PlacedLine Line, NoteSpot Spot) TabNote(EditorScreen screen, int track, int bar, int beat) =>
        NoteSpots(screen).First(note => note.Spot.Kind == StaffKind.Tab && note.Spot.Note.Beat.Voice.Bar.Staff.Track.Index == track
            && note.Spot.Note.Beat.Voice.Bar.Index == bar && note.Spot.Note.Beat.Index == beat);

    [Theory]
    // The picture starts 100 by 40 units into the window; the box is in the picture's own pixels.
    [InlineData(1.0, 130, 60)]
    [InlineData(1.5, 180, 80)]
    public void TheCursorBox_IsPutAtItsPixelsOfTheWindow(double screenScale, int left, int top)
    {
        var place = EditorOverlay.InWindowPixels(new SpotBox(30, 20, 12.4, 9.6), 100, 40, screenScale);

        Assert.Equal(new SpotBox(left, top, 12, 10), place);
    }

    [Fact]
    public void TheCursorBox_IsTheNoteSpot_ElseTheColumn()
    {
        var column = new OverlayShape(OverlayKind.CursorColumn, 1, 2, 3, 4);
        var note = new OverlayShape(OverlayKind.CursorNote, 5, 6, 7, 8);

        Assert.Equal(new SpotBox(5, 6, 7, 8), EditorOverlay.CursorBox([column, note]));
        Assert.Equal(new SpotBox(1, 2, 3, 4), EditorOverlay.CursorBox([column]));
        Assert.Null(EditorOverlay.CursorBox([]));
    }

    [Fact]
    public void TheScoreAndTheRoll_PutTheWindowsCaretOnTheirCursor_WhileTheyHaveTheKeyboard()
    {
        string overlay = AppSource.File("ScoreOverlay.cs");
        Assert.Contains("SystemCaret.Follow(this, EditorOverlay.CursorBox(Shapes ?? []), HasKeyboard);", overlay);
        Assert.Contains("SystemCaret.Release(", overlay);
        Assert.Contains("HasKeyboard=\"{Binding IsKeyboardFocusWithin, ElementName=MusicArea}\"", AppSource.File("EditorView.xaml"));
        Assert.Contains("SystemCaret.Follow(Surface, line, IsKeyboardFocusWithin);", AppSource.File("PianoRollView.xaml.cs"));
        string caret = AppSource.File("SystemCaret.cs");
        Assert.Contains("CreateCaret(", caret);
        Assert.Contains("DestroyCaret();", caret);
        Assert.DoesNotContain("ShowCaret", caret);
    }

    [Fact]
    public void ClickOnEveryNoteHead_PutsTheCursorOnIt()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var spots = NoteSpots(screen);

        foreach (var note in spots)
        {
            var (x, y) = Centre(note);
            mouse.Press(x, y, false, false);
            mouse.Release();

            var beat = note.Spot.Note.Beat;
            var cursor = screen.Cursor;
            Assert.Equal(((int)beat.Voice.Bar.Staff.Track.Index, (int)beat.Voice.Bar.Index, (int)beat.Index, note.Spot.Kind), (cursor.Track, cursor.Bar, cursor.Beat, cursor.Kind));
            Assert.Equal(note.Spot.Kind == StaffKind.Tab ? (int)note.Spot.Note.String : (int)note.Spot.Note.RealValue, note.Spot.Kind == StaffKind.Tab ? cursor.StringNumber : cursor.Pitch);
        }

        Assert.True(spots.Count > 40);
    }

    [Fact]
    public void Cursor_IsAColumnWithTheNoteBoxedAndTheSameNoteMarkedOnTheOtherStaff()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var (x, y) = Centre(TabNote(screen, 0, 1, 2));

        mouse.Press(x, y, false, false);
        var kinds = EditorOverlay.Build(screen).Select(shape => shape.Kind).ToList();

        Assert.Contains(OverlayKind.CursorColumn, kinds);
        Assert.Single(kinds, OverlayKind.CursorNote);
        Assert.Single(kinds, OverlayKind.MatchingNote);
    }

    [Fact]
    public void MovingTheCursorAndSelection_DoesNotDrawTheMusicAgain()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var linesBefore = screen.Placed.Select(placed => placed.Line).ToList();

        mouse.Press(Centre(TabNote(screen, 0, 1, 2)).X, Centre(TabNote(screen, 0, 1, 2)).Y, false, false);
        screen.Cursor.NextBeat();
        EditorOverlay.Build(screen);

        Assert.Equal(linesBefore, screen.Placed.Select(placed => placed.Line).ToList());
        Assert.All(linesBefore.Zip(screen.Placed), pair => Assert.Same(pair.First, pair.Second.Line));
    }

    [Fact]
    public void CtrlClick_AddsAndTakesOutOfTheSelection()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var first = Centre(TabNote(screen, 0, 1, 0));
        var second = Centre(TabNote(screen, 0, 1, 3));

        mouse.Press(first.X, first.Y, true, false);
        mouse.Press(second.X, second.Y, true, false);
        Assert.Equal(2, screen.Selection.Items.Count);

        mouse.Press(first.X, first.Y, true, false);
        Assert.Equal([3], screen.Selection.Items.Select(item => item.Position.Beat).ToArray());
    }

    [Fact]
    public void Click_InAddModeJoinsTheSelection_InSubtractModeTakesTheNoteOut_CtrlStillToggles()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var first = Centre(TabNote(screen, 0, 1, 0));
        var second = Centre(TabNote(screen, 0, 1, 3));

        screen.Selection.Mode = SelectionMode.Add;
        mouse.Press(first.X, first.Y, false, false);
        mouse.Press(second.X, second.Y, false, false);
        mouse.Press(second.X, second.Y, false, false);
        Assert.Equal([0, 3], screen.Selection.Items.Select(item => item.Position.Beat).Order().ToArray());

        screen.Selection.Mode = SelectionMode.Subtract;
        mouse.Press(first.X, first.Y, false, false);
        Assert.Equal([3], screen.Selection.Items.Select(item => item.Position.Beat).ToArray());

        screen.Selection.Mode = SelectionMode.New;
        mouse.Press(first.X, first.Y, true, false);
        Assert.Equal([0, 3], screen.Selection.Items.Select(item => item.Position.Beat).Order().ToArray());
    }

    [Fact]
    public void Drag_InAddModeKeepsTheOldSelection_InSubtractModeTakesTheRangeOut_AndAShorterDragGivesBack()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var start = Centre(TabNote(screen, 0, 1, 0));
        var near = Centre(TabNote(screen, 0, 1, 2));
        var far = Centre(TabNote(screen, 0, 2, 2));
        var kept = Centre(TabNote(screen, 0, 0, 0));

        mouse.Press(kept.X, kept.Y, false, false);
        mouse.Release();
        screen.Selection.Mode = SelectionMode.Add;
        mouse.Press(start.X, start.Y, false, false);
        mouse.Drag(far.X, far.Y);
        mouse.Drag(near.X, near.Y);
        mouse.Release();

        var positions = screen.Selection.Items.Select(item => item.Position).ToList();
        Assert.Contains(new BeatPosition(0, 0, 0, 0, 0), positions);
        Assert.Contains(new BeatPosition(0, 0, 1, 0, 2), positions);
        Assert.DoesNotContain(positions, position => position.Bar == 2);

        screen.Selection.Mode = SelectionMode.Subtract;
        mouse.Press(start.X, start.Y, false, false);
        mouse.Drag(near.X, near.Y);
        mouse.Release();

        positions = screen.Selection.Items.Select(item => item.Position).ToList();
        Assert.Equal([new BeatPosition(0, 0, 0, 0, 0)], positions);
    }

    [Fact]
    public void AltDrag_InAddModeKeepsTheOldSelection_InSubtractModeTakesTheBoxOut()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var kept = Centre(TabNote(screen, 0, 1, 0));
        var start = Centre(TabNote(screen, 0, 1, 1));
        var end = Centre(TabNote(screen, 0, 1, 2));

        mouse.Press(kept.X, kept.Y, false, false);
        mouse.Release();
        screen.Selection.Mode = SelectionMode.Add;
        mouse.Press(start.X, start.Y, false, true);
        mouse.Drag(end.X, end.Y);
        mouse.Release();
        Assert.Equal([0, 1, 2], screen.Selection.Items.Select(item => item.Position.Beat).Distinct().Order().ToArray());

        screen.Selection.Mode = SelectionMode.Subtract;
        mouse.Press(start.X, start.Y, false, true);
        mouse.Drag(end.X, end.Y);
        mouse.Release();
        Assert.Equal([0], screen.Selection.Items.Select(item => item.Position.Beat).Distinct().ToArray());
    }

    [Fact]
    public void Drag_SelectsTheRangeOfBeatsFromThePressToThePointer()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var start = Centre(TabNote(screen, 0, 1, 0));
        var end = Centre(TabNote(screen, 0, 2, 2));

        mouse.Press(start.X, start.Y, false, false);
        mouse.Drag(end.X, end.Y);
        mouse.Release();

        var positions = screen.Selection.Items.Select(item => item.Position).ToList();
        Assert.Contains(new BeatPosition(0, 0, 1, 0, 0), positions);
        Assert.Contains(new BeatPosition(0, 0, 2, 0, 2), positions);
        Assert.DoesNotContain(positions, position => position.Bar is < 1 or > 2);
        Assert.True(positions.Count > 8);
    }

    [Fact]
    public void CtrlDrag_DrawsTheSameBoxAsAltDrag_AndTakesBackTheToggleOfThePress()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var start = Centre(TabNote(screen, 0, 1, 1));
        var end = Centre(TabNote(screen, 0, 1, 2));

        mouse.Press(start.X, start.Y, true, false);
        mouse.Drag(end.X, end.Y);
        Assert.NotNull(mouse.DragBox);
        mouse.Release();

        Assert.All(screen.Selection.Items, item => Assert.False(item.IsWholeBeat));
        Assert.Equal([1, 2], screen.Selection.Items.Select(item => item.Position.Beat).Distinct().Order().ToArray());
    }

    [Fact]
    public void AltDrag_SelectsTheNotesInsideTheBox()
    {
        var screen = DrawnScreen();
        var mouse = new EditorMouse(screen);
        var first = TabNote(screen, 0, 1, 1);
        var last = TabNote(screen, 0, 1, 2);
        var start = Centre(first);
        var end = Centre(last);

        mouse.Press(start.X, start.Y, false, true);
        mouse.Drag(end.X, end.Y);
        Assert.NotNull(mouse.DragBox);
        Assert.Contains(OverlayKind.DragBox, EditorOverlay.Build(screen, mouse.DragBox).Select(shape => shape.Kind));
        mouse.Release();
        // The release of the button and the loss of the mouse both end the drag.
        mouse.Release();

        Assert.Null(mouse.DragBox);
        Assert.All(screen.Selection.Items, item => Assert.False(item.IsWholeBeat));
        var beats = screen.Selection.Items.Select(item => item.Position.Beat).Distinct().Order().ToArray();
        Assert.Equal([1, 2], beats);
    }

    // One chord of three notes (strings 6, 5 and 4 as alphaTex counts them) in the first bar, a tempo and a time signature drawn.
    private const string Chord = "\\title \"Chord\" . \\tempo 120 \\track \"Guitar\" :4 (3.6 2.5 0.4) 3.6 3.6 3.6 | :4 3.6 3.6 3.6 3.6 |";

    private static EditorScreen DrawnChordScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Chord), "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.Draw().Dispose();
        return screen;
    }

    private static EditResult PressKey(EditorScreen screen, string key, bool shift = false)
    {
        var row = EditorKeys.Find(key, false, shift);
        Assert.NotNull(row);
        return new EditorKeyActions(screen, new EditorToolbar(screen)).Do(row, key);
    }

    private static int NotesInFirstBeat(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Count;

    [Fact]
    public void ClickOnAChordNote_SelectsThatNoteAndDeleteTakesOnlyIt()
    {
        var screen = DrawnChordScreen();
        var mouse = new EditorMouse(screen);
        var (x, y) = Centre(TabNote(screen, 0, 0, 0));

        mouse.Press(x, y, false, false);
        mouse.Release();
        var item = Assert.Single(screen.Selection.Items);
        Assert.False(item.IsWholeBeat);
        PressKey(screen, "Delete");

        Assert.Equal(2, NotesInFirstBeat(screen));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SecondClickOnTheSameNote_SelectsTheWholeChordAndDeleteTakesAllNotes()
    {
        var screen = DrawnChordScreen();
        var mouse = new EditorMouse(screen);
        var (x, y) = Centre(TabNote(screen, 0, 0, 0));

        mouse.Press(x, y, false, false);
        mouse.Release();
        mouse.Press(x, y, false, false);
        mouse.Release();
        Assert.True(Assert.Single(screen.Selection.Items).IsWholeBeat);
        PressKey(screen, "Delete");

        Assert.Equal(0, NotesInFirstBeat(screen));
    }

    [Fact]
    public void ShiftClick_SelectsFromTheCursorToTheClickedBeatLikeShiftAndTheArrow()
    {
        var clicked = DrawnScreen();
        var start = Centre(TabNote(clicked, 0, 1, 0));
        var end = Centre(TabNote(clicked, 0, 2, 2));
        var mouse = new EditorMouse(clicked);
        mouse.Press(start.X, start.Y, false, false);
        mouse.Release();
        mouse.Press(end.X, end.Y, false, false, extend: true);
        mouse.Release();

        var keyed = DrawnScreen();
        var keyMouse = new EditorMouse(keyed);
        keyMouse.Press(start.X, start.Y, false, false);
        keyMouse.Release();
        while (keyed.Cursor.Bar != 2 || keyed.Cursor.Beat != 2)
        {
            PressKey(keyed, "Right", shift: true);
        }

        Assert.True(clicked.Selection.Items.Count > 8);
        Assert.Equal(keyed.Selection.Items, clicked.Selection.Items);
        Assert.Equal((2, 2), (clicked.Cursor.Bar, clicked.Cursor.Beat));
    }

    [Fact]
    public void HoverOverAnEmptyString_TheGhostNoteHasTheTooltipThatSaysWhatAClickDoes()
    {
        var screen = DrawnChordScreen();
        double scale = screen.DrawScale;
        var (x, y) = Centre(TabNote(screen, 0, 1, 1));
        const double TwoStringsInUnits = 26;

        var shapes = EditorOverlay.Build(screen, pointer: (x, y - (TwoStringsInUnits * scale)));

        var ghost = Assert.Single(shapes, shape => shape.Kind == OverlayKind.HoverNote);
        Assert.Equal("Click puts the cursor here, then type a fret.", ghost.Tip);
        Assert.Equal(ghost.Tip, EditorOverlay.TipAt(shapes, ghost.X + (ghost.Width / 2), ghost.Y + (ghost.Height / 2)));
    }

    [Fact]
    public void FieldAt_TheCentreOfTheDrawnTempoAndTimeSignatureGivesThatField()
    {
        var screen = DrawnChordScreen();
        double scale = screen.DrawScale;
        var placed = screen.Placed[0];

        foreach (var kind in new[] { FieldKind.Tempo, FieldKind.TimeSignature })
        {
            var box = placed.Line.Fields.First(field => field.Kind == kind).Box;
            var hit = screen.FieldAt(placed.X + ((box.X + (box.Width / 2)) * scale), placed.Y + ((box.Y + (box.Height / 2)) * scale));
            Assert.Equal(new FieldHit(kind, 0), hit);
        }
    }

    [Fact]
    public void ShortBar_IsMarkedWithTheActualAgainstTheExpectedLength()
    {
        var shapes = RedBoxes(ShortBars, repeatEndsAtBar2: false);

        Assert.NotEmpty(shapes);
        Assert.All(shapes, shape => Assert.Equal("Bar 2, Guitar, voice 1: 3 of 4 quarter notes (too short)", shape.Tip));
        var inside = shapes[0];
        Assert.Equal(shapes[0].Tip, EditorOverlay.TipAt(shapes, inside.X + (inside.Width / 2), inside.Y + (inside.Height / 2)));
        Assert.Equal("", EditorOverlay.TipAt(shapes, -5, -5));
    }

    // Bar 1 is short as a pickup is, bar 2 has 3 of its 4 quarter notes, bar 3 is full.
    private const string ShortBars = "\\title \"Short\" . \\track \"Guitar\" :4 3.6 3.6 | 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |";

    private static List<OverlayShape> RedBoxes(string song, bool repeatEndsAtBar2)
    {
        var score = TestSongs.FromAlphaTex(song);
        if (repeatEndsAtBar2)
        {
            score.MasterBars[1].RepeatCount = 2;
        }

        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.Draw().Dispose();
        return EditorOverlay.Build(screen).Where(shape => shape.Kind == OverlayKind.BarProblem).ToList();
    }

    [Fact]
    public void AShortFirstBar_AndAShortRepeatEnd_HaveNoRedBox()
    {
        Assert.Empty(RedBoxes(ShortBars, repeatEndsAtBar2: true));
    }

    [Fact]
    public void OutOfRangeNotes_AreMarkedRedOnStaffAndTab_ExactlyTheOnesOutsideTheTracksRange()
    {
        var screen = DrawnScreen();
        Assert.DoesNotContain(EditorOverlay.Build(screen), shape => shape.Kind == OverlayKind.OutOfRange);

        Assert.True(screen.Apply(new SetPitchRangeCommand(0, new PitchRange(44, 88))).Success);
        var marked = EditorOverlay.Build(screen).Where(shape => shape.Kind == OverlayKind.OutOfRange).ToList();

        var outside = NoteSpots(screen).Where(note => note.Spot.Note.Beat.Voice.Bar.Staff.Track.Index == 0 && note.Spot.Note.RealValue < 44).ToList();
        Assert.NotEmpty(outside);
        Assert.Equal(outside.Count, marked.Count);
        Assert.All(outside, note =>
        {
            var (x, y) = Centre(note);
            Assert.Contains(marked, shape => shape.Contains(x, y));
        });
        Assert.All(marked, shape => Assert.EndsWith("is below the range of this track (G#2 to E6)", shape.Tip));
    }
    [Theory]
    [InlineData("\\title \"H\" . \\track \"G\" :4 3.6 3.6 3.6 3.6 |", "then type a fret.")]
    [InlineData("\\title \"H\" . \\track \"P\" \\instrument piano C4.4 E4.4 G4.4 C5.4 |", "then type a letter A to G.")]
    [InlineData("\\title \"H\" . \\track \"D\" \\instrument percussion :4 36 38 42 38 |", "Percussion pane (Ctrl+0).")]
    public void TheHintUnderThePointer_SaysHowThisTrackTakesANote(string alphaTex, string ending)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        screen.SetViewport(AreaWidth, AreaHeight, 1);
        screen.Draw().Dispose();
        var placed = screen.Placed[0];
        var beat = placed.Line.Beats.First(spot => spot.Beat.Index == 1);
        double x = placed.X + ((beat.Box.X + (beat.Box.Width / 2)) * screen.DrawScale);

        var hints = Enumerable.Range(0, AreaHeight)
            .SelectMany(y => EditorOverlay.Build(screen, pointer: (x, y)))
            .Where(shape => shape.Kind == OverlayKind.HoverNote)
            .Select(shape => shape.Tip)
            .Distinct()
            .ToList();

        Assert.EndsWith(ending, Assert.Single(hints));
    }

    [Fact]
    public void TheStatusLine_ShowsTheHintOfTheFaintNote() =>
        Assert.Contains("Kind == OverlayKind.HoverNote)?.Tip", AppSource.File("ViewModels", "EditorViewModel.cs"));

}
