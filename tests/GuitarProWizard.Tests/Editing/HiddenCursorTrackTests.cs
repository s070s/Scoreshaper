using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>No route leaves the cursor in a track that is hidden with its tick: the next key would change music nobody sees.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class HiddenCursorTrackTests
{
    private const string ThreeTracks = "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | "
        + "\\track \"B\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"C\" :4 1.5 2.5 3.5 4.5 | 1.5 2.5 3.5 4.5 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(ThreeTracks), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        return screen;
    }

    [Fact]
    public void OverviewPress_OnTheRowOfAHiddenTrack_ShowsItAgain()
    {
        using var screen = Open();
        var overview = new SongOverview(screen);
        overview.Rebuild();
        screen.SetTracks([0]);

        Assert.True(overview.Press(100, overview.RowTop(1) + (overview.RowHeight / 2), 800));

        Assert.True(screen.ShowCursor());
        Assert.Equal([0, 1], screen.ShownTracks);
    }

    [Fact]
    public void OverviewMove_ToAHiddenTrack_ShowsItAgain()
    {
        using var screen = Open();
        var overview = new SongOverview(screen);
        overview.Rebuild();
        screen.SetTracks([0]);

        overview.Move(OverviewMove.TrackBelow);

        Assert.True(screen.ShowCursor());
        Assert.Equal([0, 1], screen.ShownTracks);
    }

    [Fact]
    public void StripTrackMenu_OfAHiddenTrack_ShowsItAgain()
    {
        using var screen = Open();
        screen.SetTracks([0]);
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));

        menu.Select(null, 1);

        Assert.Equal([0, 1], screen.ShownTracks);
    }

    [Fact]
    public void GoToMark_AndSongCheckGoTo_ShowTheHiddenTrack()
    {
        using var screen = Open();
        screen.SetTracks([0]);
        var note = screen.Score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];

        screen.GoToMark(new NoteMark(1, 1, (int)note.Beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue, AfterBend: false));
        screen.ShowCursor();

        Assert.Equal([0, 1], screen.ShownTracks);

        var row = new SongCheckRow(new SongCheckProblem(SongCheckKind.BarLength, 2, 0, 1, 0, "Too long"), "C");
        new SongCheckWindowState(screen, onlyBarLengths: true).GoTo(row);
        screen.ShowCursor();

        Assert.Equal([0, 1, 2], screen.ShownTracks);
    }

    [Fact]
    public void Undo_OfAChangeInAHiddenTrack_ShowsIt()
    {
        using var screen = Open();
        screen.ActiveTrack = 1;
        Assert.True(screen.Apply(new TestEditCommand(1, 0, 0, beat => beat.Notes[0].IsPalmMute = true, "Palm mute")).Success);
        screen.ActiveTrack = 0;
        screen.SetTracks([0]);

        Assert.True(screen.Undo().Success);
        screen.ShowCursor();

        Assert.Equal(1, screen.Cursor.Track);
        Assert.Equal([0, 1], screen.ShownTracks);
    }

    [Theory]
    [InlineData(1, new[] { 0, 2 }, 0)]
    [InlineData(2, new[] { 0, 1 }, 1)]
    [InlineData(0, new[] { 2 }, 2)]
    public void Unticking_TheCursorsTrack_MovesTheCursorToTheNearestShownTrackAtTheSameBar(int cursorTrack, int[] ticked, int expectedTrack)
    {
        using var screen = Open();
        screen.ActiveTrack = cursorTrack;
        screen.Cursor.GoToBar(1);

        screen.SetTickedTracks(ticked);

        Assert.Equal((expectedTrack, 1), (screen.Cursor.Track, screen.Cursor.Bar));
        Assert.Equal(ticked, screen.ShownTracks);
    }
}
