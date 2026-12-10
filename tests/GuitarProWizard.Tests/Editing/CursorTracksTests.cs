using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class CursorTracksTests
{
    // A guitar and a bass; the first guitar bar has only 3 of its 4 quarter notes.
    private const string Band =
        "\\title \"Tracks\" . \\track \"Guitar\" :4 3.6 3.6 3.6 | :4 3.6 3.6 2.5 0.4 | :4 0.6 2.5 2.4 3.5 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 | :4 0.4 3.4 2.3 0.3 |";

    private static (EditorScreen Screen, EditorKeyActions Keys) Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Band), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return (screen, new EditorKeyActions(screen, new EditorToolbar(screen)));
    }

    private static EditResult Press(EditorKeyActions keys, string key, bool ctrl = false, bool shift = false)
    {
        var row = EditorKeys.Find(key, ctrl, shift);
        Assert.NotNull(row);
        return keys.Do(row, key);
    }

    private static (int Track, int Bar, int Beat) Spot(EditorCursor cursor) => (cursor.Track, cursor.Bar, cursor.Beat);

    private static List<OverlayShape> CursorBoxes(EditorScreen screen) =>
        EditorOverlay.Build(screen).Where(shape => shape.Kind == OverlayKind.CursorNote).ToList();

    [Fact]
    public void ActiveTrack_ChoosingATrack_PutsTheCursorInItAtTheSameBar()
    {
        var (screen, _) = Open();
        screen.Cursor.GoToBar(1);
        screen.Cursor.NextBeat();
        screen.Selection.SelectSong(screen.Score);

        screen.ActiveTrack = 1;

        Assert.Equal((1, 1, 1), Spot(screen.Cursor));
        Assert.Equal(1, screen.ActiveTrack);
        Assert.True(screen.Selection.IsEmpty);
    }

    [Fact]
    public void ActiveTrack_WhenTheOtherTrackHasNoSuchBeat_GoesToTheFirstBeatOfTheBar()
    {
        var (screen, _) = Open();
        screen.ActiveTrack = 1;
        screen.Cursor.BarEnd();
        Assert.Equal(3, screen.Cursor.Beat);

        screen.ActiveTrack = 0;

        Assert.Equal((0, 0, 0), Spot(screen.Cursor));
    }

    [Fact]
    public void ActiveTrack_ThenTyping_PutsTheNoteInThatTrack()
    {
        var (screen, keys) = Open();
        screen.ActiveTrack = 1;

        Assert.True(Press(keys, "D5").Success);

        var bass = screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0];
        var guitar = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal(5, bass.Notes.Single(note => note.String == 1).Fret);
        Assert.Equal(3, guitar.Notes.Single().Fret);
    }

    [Fact]
    public void TrackKeys_StepThroughTheTracksAndStopAtTheEnds()
    {
        var (screen, keys) = Open();
        screen.Cursor.GoToBar(2);

        Assert.True(Press(keys, "Down", ctrl: true, shift: true).Success);
        Assert.Equal((1, 2, 0), Spot(screen.Cursor));
        Press(keys, "Down", ctrl: true, shift: true);
        Assert.Equal(1, screen.Cursor.Track);
        Press(keys, "Up", ctrl: true, shift: true);
        Press(keys, "Up", ctrl: true, shift: true);
        Assert.Equal((0, 2, 0), Spot(screen.Cursor));
        Assert.Equal(0, screen.ActiveTrack);
    }

    [Fact]
    public void TrackKeys_AreInTheKeyListAndTheTrackMenu()
    {
        var (screen, keys) = Open();
        var menu = new EditorMenu(screen, new EditorToolbar(screen), keys);

        Assert.Equal("Ctrl+Shift+Down", EditorKeys.ShortcutOf(EditorAction.NextTrack));
        Assert.Equal("Ctrl+Shift+Up", EditorKeys.ShortcutOf(EditorAction.PreviousTrack));
        var items = menu.Items(MenuTarget.Track);
        Assert.Contains(items, item => item.Label == "Next track" && item.Shortcut == "Ctrl+Shift+Down");
        Assert.True(items.First(item => item.Label == "Next track").Run!().Success);
        Assert.Equal(1, screen.Cursor.Track);
    }

    [Fact]
    public void Undo_PutsTheCursorOnTheChangedPlace_AndRedoToo()
    {
        var (screen, keys) = Open();
        screen.Cursor.GoToBar(2, 1);
        screen.Cursor.NextBeat();
        screen.Cursor.StringUp();
        Assert.True(Press(keys, "D7").Success);
        screen.Cursor.GoToBar(0, 0);

        Assert.True(screen.Undo().Success);
        Assert.Equal((1, 2, 1), Spot(screen.Cursor));
        Assert.Equal(2, screen.Cursor.StringNumber);

        screen.Cursor.GoToBar(0, 0);
        Assert.True(screen.Redo().Success);
        Assert.Equal((1, 2, 1), Spot(screen.Cursor));
    }

    [Fact]
    public void Undo_OfAnEntryAtTheEndOfTheSong_PutsTheCursorAtTheEnd()
    {
        var (screen, keys) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);
        Assert.True(Press(keys, "D2").Success);
        screen.Cursor.GoToBar(0, 0);

        Assert.True(screen.Undo().Success);

        Assert.True(screen.Cursor.IsAtEnd);
        Assert.Equal(3, screen.Cursor.Bar);
    }

    [Fact]
    public void SongEndKey_AndTheLastBarButton_GoToTheSamePlace()
    {
        var (screen, keys) = Open();
        using var transport = new EditorTransport(screen, Path.Combine(Path.GetTempPath(), "ScoreShaperTests", Guid.NewGuid().ToString("N")));

        Press(keys, "End", ctrl: true);
        var byKey = Spot(screen.Cursor);
        screen.Cursor.GoToBar(0);
        transport.Step(PlayStep.LastBar);

        Assert.Equal(byKey, Spot(screen.Cursor));
        Assert.Equal((0, 2, 3), byKey);
    }

    [Fact]
    public void Overlay_DrawsTheCursorBoxOnItsStringEvenWithNoNote_AndItMovesWithTheString()
    {
        var (screen, _) = Open();
        var onNote = CursorBoxes(screen).Single();

        screen.Cursor.StringUp();
        Assert.Null(screen.Cursor.MatchingNote);
        var emptyString = CursorBoxes(screen).Single();

        Assert.True(emptyString.Y < onNote.Y, "A higher string is drawn higher.");
        Assert.Equal(onNote.X + (onNote.Width / 2), emptyString.X + (emptyString.Width / 2), 0.5);
    }

    [Fact]
    public void Overlay_DrawsTheCursorBoxOnTheStaffPitchWithNoNote()
    {
        var (screen, _) = Open();
        screen.Cursor.SwitchStaff();

        var before = CursorBoxes(screen).Single();
        screen.Cursor.PitchStep(1);
        var higher = CursorBoxes(screen).Single();

        Assert.Null(screen.Cursor.MatchingNote);
        Assert.True(higher.Y < before.Y, "A higher pitch is drawn higher.");
    }

    [Fact]
    public void Overlay_AtTheEndOfTheSong_DrawsAColumnAfterTheLastBarWithTheBox()
    {
        var (screen, _) = Open();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var shapes = EditorOverlay.Build(screen);

        var lastBarEnd = screen.Placed.SelectMany(placed => placed.Line.Staves.Where(staff => staff.Bar.Staff.Track.Index == 0 && staff.Bar.Index == 2)
            .Select(staff => placed.X + ((staff.Box.X + staff.Box.Width) * screen.DrawScale))).Max();
        var column = shapes.Where(shape => shape.Kind == OverlayKind.CursorColumn).ToList();
        Assert.NotEmpty(column);
        Assert.All(column, shape => Assert.True(shape.X >= lastBarEnd - 0.001));
        Assert.Single(shapes, shape => shape.Kind == OverlayKind.CursorNote);
    }
}
