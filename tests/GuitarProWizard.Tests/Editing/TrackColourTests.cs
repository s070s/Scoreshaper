using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The track colour (SS-ED4-TRACK-COLOUR): eight colours of the roll, kept in the settings by song file path and never in the song.</summary>
public sealed class TrackColourTests(ITestOutputHelper output) : IDisposable
{
    private const string TwoTracks = "\\title \"C\" . \\track \"Lead\" :4 3.6 5.6 7.6 8.6 | \\track \"Bass\" :4 3.6 3.6 3.6 3.6 |";

    private readonly TempFolder folder = new("trackcolour");

    public void Dispose() => folder.Dispose();

    private static Score Song() => TestSongs.FromAlphaTex(TwoTracks);

    private static EditorScreen Open(Score score, string path = "") => new(new EditorSong(score, path, SongPlace.New, [], []));

    [Fact]
    public void TheEightNames_AreTheEightColoursOfTheRoll()
    {
        Assert.Equal(RollTrackColours.Count, TrackColours.Names.Count);
        Assert.Equal(TrackColours.Names.Count, TrackColours.Names.Distinct().Count());
    }

    [Fact]
    public void ATrackHasNoColourUntilGivenOne_AndTakesItAwayWithNull()
    {
        var score = Song();
        Assert.Null(TrackColours.Of(score.Tracks[0]));

        TrackColours.Set(score.Tracks[0], 3);
        Assert.Equal(3, TrackColours.Of(score.Tracks[0]));
        Assert.Null(TrackColours.Of(score.Tracks[1]));

        TrackColours.Set(score.Tracks[0], null);
        Assert.Null(TrackColours.Of(score.Tracks[0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => TrackColours.Set(score.Tracks[0], 8));
    }

    [Fact]
    public void Store_KeepsTheColoursByFilePath_AndAnotherSongOfThatPathGetsThemBack()
    {
        var store = new TrackColourStore(folder.Path);
        var score = Song();
        TrackColours.Set(score.Tracks[1], 5);
        string path = Path.Combine(folder.Path, "Songs", "a.gp");

        store.Save(path, score);
        var reopened = Song();
        store.Load(path.ToLowerInvariant(), reopened);

        Assert.Null(TrackColours.Of(reopened.Tracks[0]));
        Assert.Equal(5, TrackColours.Of(reopened.Tracks[1]));
        var elsewhere = Song();
        store.Load(Path.Combine(folder.Path, "other.gp"), elsewhere);
        Assert.Null(TrackColours.Of(elsewhere.Tracks[1]));
        Assert.Contains("\"colour\":5", File.ReadAllText(Path.Combine(folder.Path, "track-colours.json")));
    }

    [Fact]
    public void Store_WritesNothingForASongWithoutColours_AndForgetsTheEntryWhenTheLastColourGoes()
    {
        var store = new TrackColourStore(folder.Path);
        var score = Song();
        string path = Path.Combine(folder.Path, "a.gp");
        string file = Path.Combine(folder.Path, "track-colours.json");

        store.Save(path, score);
        Assert.False(File.Exists(file));

        TrackColours.Set(score.Tracks[0], 0);
        store.Save(path, score);
        TrackColours.Set(score.Tracks[0], null);
        store.Save(path, score);
        var reopened = Song();
        store.Load(path, reopened);
        Assert.Null(TrackColours.Of(reopened.Tracks[0]));
    }

    [Fact]
    public void Store_IgnoresAFileItCannotRead_AndAColourThatNoLongerFits()
    {
        Directory.CreateDirectory(folder.Path);
        string path = Path.Combine(folder.Path, "a.gp");
        File.WriteAllText(Path.Combine(folder.Path, "track-colours.json"), "not json");
        var score = Song();

        new TrackColourStore(folder.Path).Load(path, score);

        Assert.Null(TrackColours.Of(score.Tracks[0]));
        File.WriteAllText(Path.Combine(folder.Path, "track-colours.json"),
            "{\"version\":1,\"songs\":{\"" + Path.GetFullPath(path).ToUpperInvariant().Replace("\\", "\\\\") + "\":[{\"track\":9,\"colour\":1},{\"track\":0,\"colour\":99},{\"track\":1,\"colour\":2}]}}");
        new TrackColourStore(folder.Path).Load(path, score);
        Assert.Equal((null, 2), (TrackColours.Of(score.Tracks[0]), TrackColours.Of(score.Tracks[1])));
    }

    [Fact]
    public void ScreenColour_IsNoUndoStep_LeavesTheSavedSongAsItWas_AndIsKeptUnderTheSongPath()
    {
        var previous = TrackColours.Store;
        TrackColours.Store = new TrackColourStore(folder.Path);
        try
        {
            var screen = Open(Song());
            string path = Path.Combine(folder.Path, "song.gp");
            screen.SongPath = () => path;
            var before = EditTestHelper.SavedContent(screen.Score);
            int changes = 0;
            screen.TrackColoursChanged += () => changes++;

            Assert.True(screen.SetTrackColour(1, 4).Success);

            Assert.Equal(1, changes);
            Assert.Equal(0, screen.History.UndoSteps);
            Assert.Equal(4, TrackColours.Of(screen.Score.Tracks[1]));
            Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
            var reopened = Song();
            TrackColours.Store.Load(path, reopened);
            Assert.Equal(4, TrackColours.Of(reopened.Tracks[1]));
            Assert.False(screen.SetTrackColour(5, 1).Success);
            Assert.False(screen.SetTrackColour(0, 8).Success);
        }
        finally
        {
            TrackColours.Store = previous;
        }
    }

    [Fact]
    public void TrackMenu_HasTheEightColoursAndNoColour_AndTheBarMenuHasTheSameLines()
    {
        var screen = Open(Song());
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar));
        var track = menu.TrackEntry(EditorMenuBar.ColourLine);

        Assert.NotNull(track);
        Assert.Equal([.. TrackColours.Names, EditorMenuBar.NoColourLine], track!.Children!.Select(entry => entry.Label));
        var barGroup = EditorMenuBar.Menus.Single(item => item.Title == "Track").Items.Single(item => item.Label == EditorMenuBar.ColourLine);
        Assert.Equal(track.Children!.Select(entry => entry.Label), barGroup.Children!.Select(item => item.TrackLine));

        Assert.True(menu.TrackEntry("Purple")!.Run!().Success);
        Assert.Equal(1, TrackColours.Of(screen.Score.Tracks[screen.Cursor.Track]));
        Assert.True(menu.TrackEntry(EditorMenuBar.NoColourLine)!.Run!().Success);
        Assert.Null(TrackColours.Of(screen.Score.Tracks[screen.Cursor.Track]));
    }

    [Fact]
    public void Overview_ShowsTheColourOfEachRow()
    {
        var screen = Open(Song());
        var overview = new SongOverview(screen);
        screen.SetTrackColour(1, 6);

        Assert.Null(overview.ColourOf(0));
        Assert.Equal(6, overview.ColourOf(1));
        Assert.Null(overview.ColourOf(7));
    }

    [Fact]
    public void TheEditorsColour_NeverTouchesTheSong_AlphaTabsOwnTrackColorSurvivesAGuitarProSaveAsItIs()
    {
        var screen = Open(Song());
        var own = screen.Score.Tracks[0].Color;
        screen.Score.Tracks[1].Color = new Color(10, 200, 30, 255);
        Assert.True(screen.SetTrackColour(0, 2).Success);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(screen.Score));

        // The colour the person chose is not written into the file; alphaTab's own Track.Color (which the editor never sets) is kept by a save.
        Assert.Equal((own.R, own.G, own.B, own.A), (reopened.Tracks[0].Color.R, reopened.Tracks[0].Color.G, reopened.Tracks[0].Color.B, reopened.Tracks[0].Color.A));
        Assert.Equal((10, 200, 30, 255), (reopened.Tracks[1].Color.R, reopened.Tracks[1].Color.G, reopened.Tracks[1].Color.B, reopened.Tracks[1].Color.A));
        output.WriteLine("A Guitar Pro save keeps alphaTab's Track.Color; the editor's colour stays in the settings, as the task says.");
    }
}
