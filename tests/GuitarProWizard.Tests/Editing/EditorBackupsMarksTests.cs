using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A restored backup copy brings its own track colours, pitch ranges and parts: the lists beside the song file go by the track numbers of the last save.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class EditorBackupsMarksTests : IDisposable
{
    private const string ThreeTracks = "\\title \"M\" . \\track \"Lead\" :4 3.6 5.6 7.6 8.6 | "
        + "\\track \"Second\" :4 3.5 3.5 3.5 3.5 | \\track \"Third\" :4 3.4 3.4 3.4 3.4 |";

    private readonly TempFolder folder = new("backupmarks");
    private readonly TrackColourStore previousColours = TrackColours.Store;
    private readonly PartStore previousParts = SongParts.Store;
    private readonly TrackRangeStore previousRanges = TrackRanges.Store;

    public EditorBackupsMarksTests()
    {
        TrackColours.Store = new TrackColourStore(folder.Path);
        SongParts.Store = new PartStore(folder.Path);
        TrackRanges.Store = new TrackRangeStore(folder.Path);
    }

    public void Dispose()
    {
        TrackColours.Store = previousColours;
        SongParts.Store = previousParts;
        TrackRanges.Store = previousRanges;
        folder.Dispose();
    }

    private string SongPath => Path.Combine(folder.Path, "song.gp");

    private static Score MarkedSong()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        TrackColours.Set(score.Tracks[0], 3);
        TrackRanges.Set(score.Tracks[0], new PitchRange(40, 70));
        Assert.Equal("", SongParts.Add(score, "Solo", out var part));
        part!.Tracks.RemoveRange(1, 2);
        return score;
    }

    // Writes a copy of the song after its first track was moved to the end, and restores it.
    private EditorScreen RestoreAfterAMove(Score score, string songPath)
    {
        Assert.True(new MoveTrackCommand(0, 2).Apply(score).Success);
        return RestoreACopy(score, songPath);
    }

    private EditorScreen RestoreACopy(Score score, string songPath)
    {
        var backups = new EditorBackups(Path.Combine(folder.Path, "copies"), isDemo: false);
        var info = new BackupInfo(songPath, songPath.Length == 0 ? "new1" : "", "song.gp");
        Assert.Equal("", backups.Write(info, score));

        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song;

        Assert.NotNull(restored);
        return new EditorScreen(restored);
    }

    private static string MarksOf(Score score)
    {
        var colours = score.Tracks.Select(track => TrackColours.Of(track)?.ToString(CultureInfo.InvariantCulture) ?? "-");
        var ranges = score.Tracks.Select(track => TrackRanges.Custom(track)?.Low.ToString(CultureInfo.InvariantCulture) ?? "-");
        var parts = SongParts.Of(score).Select(part => part.Name + ":" + string.Join("+", part.Tracks.Select(track => track.Name)));
        return $"{string.Join(",", colours)}|{string.Join(",", ranges)}|{string.Join(",", parts)}";
    }

    [Fact]
    public void AfterATrackMove_TheRestoredSongHasColourRangeAndPartOnTheSameTracks()
    {
        var saved = MarkedSong();
        TrackColours.Store.Save(SongPath, saved);
        TrackRanges.Store.Save(SongPath, saved);
        SongParts.Store.Save(SongPath, saved);

        var screen = RestoreAfterAMove(saved, SongPath);

        Assert.Equal("-,-,3|-,-,40|Solo:Lead", MarksOf(screen.Score));
    }

    [Fact]
    public void ARestoredNewSongWithoutAFile_KeepsColourRangeAndPart()
    {
        var screen = RestoreAfterAMove(MarkedSong(), "");

        Assert.Equal("-,-,3|-,-,40|Solo:Lead", MarksOf(screen.Score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AColourThatWentBeforeTheCopy_DoesNotComeBackFromTheListBesideTheFile(bool deletesTheTrack)
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        TrackColours.Set(score.Tracks[1], 3);
        TrackColours.Store.Save(SongPath, score);
        if (deletesTheTrack)
        {
            Assert.True(new DeleteTrackCommand(1).Apply(score).Success);
        }
        else
        {
            TrackColours.Set(score.Tracks[1], null);
        }

        var restored = RestoreACopy(score, SongPath);

        Assert.All(restored.Score.Tracks, track => Assert.Null(TrackColours.Of(track)));
    }

    [Fact]
    public void ACopyWithoutTheEntry_TakesTheListsBesideTheFile()
    {
        var saved = MarkedSong();
        TrackColours.Store.Save(SongPath, saved);
        // A copy of an earlier version: the written song alone, without the entry.
        var backups = new EditorBackups(Path.Combine(folder.Path, "copies"), isDemo: false);
        var earlier = new BackupCopy(TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(ThreeTracks)), "");
        Assert.Equal("", backups.Write(new BackupInfo(SongPath, "", "song.gp"), earlier));

        var restored = EditorBackups.Restore(backups.LeftOver().Single(), folder.Path, folder.Path).Song;

        Assert.NotNull(restored);
        Assert.Equal("3,-,-|-,-,-|", MarksOf(new EditorScreen(restored).Score));
    }
}
