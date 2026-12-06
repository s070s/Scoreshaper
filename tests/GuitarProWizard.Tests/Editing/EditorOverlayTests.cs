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

    private static (double X, double Y) Centre((PlacedLine Line, NoteSpot Spot) note) =>
        (note.Line.X + note.Spot.Box.X + (note.Spot.Box.Width / 2), note.Line.Y + note.Spot.Box.Y + (note.Spot.Box.Height / 2));

    private static (PlacedLine Line, NoteSpot Spot) TabNote(EditorScreen screen, int track, int bar, int beat) =>
        NoteSpots(screen).First(note => note.Spot.Kind == StaffKind.Tab && note.Spot.Note.Beat.Voice.Bar.Staff.Track.Index == track
            && note.Spot.Note.Beat.Voice.Bar.Index == bar && note.Spot.Note.Beat.Index == beat);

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

        Assert.Null(mouse.DragBox);
        Assert.All(screen.Selection.Items, item => Assert.False(item.IsWholeBeat));
        var beats = screen.Selection.Items.Select(item => item.Position.Beat).Distinct().Order().ToArray();
        Assert.Equal([1, 2], beats);
    }

    [Fact]
    public void ShortBar_IsMarkedWithTheActualAgainstTheExpectedLength()
    {
        var screen = DrawnScreen();

        var shapes = EditorOverlay.Build(screen).Where(shape => shape.Kind == OverlayKind.BarProblem).ToList();

        Assert.NotEmpty(shapes);
        Assert.All(shapes, shape => Assert.Equal("Bar 1, Guitar, voice 1: 3 of 4 quarter notes (too short)", shape.Tip));
        var inside = shapes[0];
        Assert.Equal(shapes[0].Tip, EditorOverlay.TipAt(shapes, inside.X + (inside.Width / 2), inside.Y + (inside.Height / 2)));
        Assert.Equal("", EditorOverlay.TipAt(shapes, -5, -5));
    }
}
