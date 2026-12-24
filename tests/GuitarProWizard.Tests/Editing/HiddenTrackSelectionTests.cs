using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A drag, a Shift click and Invert selection never take a track that is hidden.</summary>
public class HiddenTrackSelectionTests
{
    private const string ThreeTracks =
        "\\title \"Hidden\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | \\track \"B\" :4 1.6 1.6 1.6 1.6 | \\track \"C\" :4 7.6 7.6 7.6 7.6 |";

    private static EditorScreen OpenWithTheMiddleTrackHidden()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(ThreeTracks), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.SetTracks([0, 2]);
        screen.Draw().Dispose();
        return screen;
    }

    private static (double X, double Y) TabNote(EditorScreen screen, int track, int beat)
    {
        var (placed, spot) = screen.Placed.SelectMany(placed => placed.Line.Notes.Select(spot => (placed, spot)))
            .First(item => item.spot.Kind == StaffKind.Tab && item.spot.Note.Beat.Voice.Bar.Staff.Track.Index == track && item.spot.Note.Beat.Index == beat);
        return (placed.X + ((spot.Box.X + (spot.Box.Width / 2)) * screen.DrawScale), placed.Y + ((spot.Box.Y + (spot.Box.Height / 2)) * screen.DrawScale));
    }

    private static int[] SelectedTracks(EditorScreen screen) => screen.Selection.Items.Select(item => item.Position.Track).Distinct().Order().ToArray();

    private static void AssertDeleteLeavesTheHiddenTrack(EditorScreen screen)
    {
        var hidden = EditTestHelper.NoteFacts(screen.Score).Where(note => note.Track == 1).ToList();
        Assert.True(screen.Apply(new DeleteSelectionCommand(screen.Selection.Items)).Success);
        Assert.Equal(hidden, EditTestHelper.NoteFacts(screen.Score).Where(note => note.Track == 1).ToList());
    }

    [Theory]
    [InlineData(SelectionMode.New)]
    [InlineData(SelectionMode.Add)]
    public void Drag_OverAHiddenTrack_DoesNotSelectIt(SelectionMode mode)
    {
        var screen = OpenWithTheMiddleTrackHidden();
        screen.Selection.Mode = mode;
        var mouse = new EditorMouse(screen);
        var (startX, startY) = TabNote(screen, 0, 0);
        var (endX, endY) = TabNote(screen, 2, 3);

        mouse.Press(startX, startY, false, false);
        mouse.Drag(endX, endY);
        mouse.Release();

        Assert.Equal([0, 2], SelectedTracks(screen));
        AssertDeleteLeavesTheHiddenTrack(screen);
    }

    [Fact]
    public void ShiftClick_OverAHiddenTrack_DoesNotSelectIt()
    {
        var screen = OpenWithTheMiddleTrackHidden();
        var mouse = new EditorMouse(screen);
        var (startX, startY) = TabNote(screen, 0, 0);
        var (endX, endY) = TabNote(screen, 2, 3);
        mouse.Press(startX, startY, false, false);
        mouse.Release();

        mouse.Press(endX, endY, false, false, extend: true);
        mouse.Release();

        Assert.Equal([0, 2], SelectedTracks(screen));
        AssertDeleteLeavesTheHiddenTrack(screen);
    }

    [Fact]
    public void Invert_OverAHiddenTrack_DoesNotSelectIt()
    {
        var screen = OpenWithTheMiddleTrackHidden();
        screen.Selection.Toggle(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        screen.Selection.Toggle(screen.Score.Tracks[2].Staves[0].Bars[0].Voices[0].Beats[3]);

        Assert.True(EditorTools.Registry.ForAction(EditorAction.InvertSelection)!.Run(screen, new ToolValues()).Success);

        Assert.Equal([0, 2], SelectedTracks(screen));
        AssertDeleteLeavesTheHiddenTrack(screen);
    }
}
