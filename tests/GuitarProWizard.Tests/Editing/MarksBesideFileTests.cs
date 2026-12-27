using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Track colours and parts are kept by the places of the tracks, so they are written at once only while the tracks are those of the file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MarksBesideFileTests : IDisposable
{
    private const string ThreeTracks = "\\title \"M\" . \\track \"Lead\" :4 3.6 5.6 7.6 8.6 | "
        + "\\track \"Second\" :4 3.5 3.5 3.5 3.5 | \\track \"Third\" :4 3.4 3.4 3.4 3.4 |";

    private readonly TempFolder folder = new("marksbeside");
    private readonly TrackColourStore previousColours = TrackColours.Store;
    private readonly PartStore previousParts = SongParts.Store;

    public MarksBesideFileTests()
    {
        TrackColours.Store = new TrackColourStore(folder.Path);
        SongParts.Store = new PartStore(folder.Path);
    }

    public void Dispose()
    {
        TrackColours.Store = previousColours;
        SongParts.Store = previousParts;
        folder.Dispose();
    }

    private string SongPath => Path.Combine(folder.Path, "song.gp");

    private static Score Song() => TestSongs.FromAlphaTex(ThreeTracks);

    private EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(Song(), SongPath, SongPlace.New, [], []));
        screen.SongPath = () => SongPath;
        return screen;
    }

    // The colour of each track as the next opening of the file would give it.
    private string KeptColours()
    {
        var reopened = Song();
        TrackColours.Store.Load(SongPath, reopened);
        return string.Join(",", reopened.Tracks.Select(track => TrackColours.Of(track)?.ToString(CultureInfo.InvariantCulture) ?? "-"));
    }

    [Fact]
    public void WithTheTracksOfTheFile_AColourIsKeptAtOnce()
    {
        var screen = Open();

        screen.SetTrackColour(1, 4);

        Assert.Equal("-,4,-", KeptColours());
    }

    [Fact]
    public void AfterAMoveThatIsNotSaved_ANewColourIsNotWritten()
    {
        var screen = Open();
        Assert.True(screen.Apply(new MoveTrackCommand(2, -1)).Success);

        screen.SetTrackColour(1, 4);

        Assert.Equal("-,-,-", KeptColours());
    }

    [Fact]
    public void AfterARenameThatIsNotSaved_ANewColourIsNotWritten()
    {
        var screen = Open();
        Assert.True(screen.Apply(new SetTrackNameCommand(0, "Solo", "So")).Success);

        screen.SetTrackColour(0, 4);

        Assert.Equal("-,-,-", KeptColours());
    }

    [Fact]
    public void AColourThatWaited_IsWrittenWhenAnUndoBringsTheTracksBack()
    {
        var screen = Open();
        Assert.True(screen.Apply(new MoveTrackCommand(2, -1)).Success);
        screen.SetTrackColour(0, 4);

        Assert.True(screen.Undo().Success);

        Assert.Equal("4,-,-", KeptColours());
    }

    [Fact]
    public void AfterASave_TheNewOrderCountsAsTheFiles()
    {
        var screen = Open();
        Assert.True(screen.Apply(new MoveTrackCommand(2, -1)).Success);
        screen.History.MarkSaved();

        screen.SetTrackColour(0, 4);

        Assert.True(TrackColours.Store.Has(SongPath));
    }

    [Fact]
    public void ARestoredBackupCopy_WritesNothingUntilItIsSaved()
    {
        var screen = Open();
        screen.History.MarkUnsaved();

        screen.SetTrackColour(0, 4);

        Assert.False(TrackColours.Store.Has(SongPath));
    }

    [Fact]
    public void PartsFollowTheSameRule()
    {
        var screen = Open();
        Assert.True(screen.Apply(new MoveTrackCommand(2, -1)).Success);
        Assert.Equal("", SongParts.Add(screen.Score, "All of them", out _));

        screen.KeepParts();
        Assert.False(SongParts.Store.HasParts(SongPath));

        Assert.True(screen.Undo().Success);
        Assert.True(SongParts.Store.HasParts(SongPath));
    }
}
