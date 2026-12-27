using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Watching;

/// <summary>Songs of the watch folder keep waiting while the save drive is nearly full, and the window's thread is not held up.</summary>
public class WaitingSongsTests
{
    private const long BytesPerMegabyte = 1024 * 1024;

    private static string Watch() => AppSource.File("ViewModels", "MainViewModel.Watch.cs");

    [Fact]
    public void ARefusedLook_KeepsTheSongs_AndRoomGivesThemOnce()
    {
        var waiting = new WaitingSongs();
        waiting.Add(["a.gp", "b.gp"]);

        Assert.Empty(waiting.Take(hasRoom: false));
        Assert.Equal(2, waiting.Count);
        Assert.Equal(2, waiting.Take(hasRoom: true).Count);
        Assert.Empty(waiting.Take(hasRoom: true));
    }

    [Fact]
    public void Stopped_GivesNone()
    {
        var waiting = new WaitingSongs();
        waiting.Add(["a.gp"]);

        waiting.Clear();

        Assert.Empty(waiting.Take(hasRoom: true));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(40, true)]
    public void RoomIsRefusedOnlyBelowTheLineOfARun(int freeMegabytes, bool hasRoom) =>
        Assert.Equal(hasRoom, WaitingSongs.HasRoom(freeMegabytes * BytesPerMegabyte));

    [Fact]
    public void TheNotice_SaysHowMuchToFreeAndHowManyWait()
    {
        Assert.Equal("The drive of the save folder is nearly full (4 MB free). Free up at least 10 MB: the 3 waiting songs are then made by themselves.",
            WaitingSongs.NoRoomText(4 * BytesPerMegabyte, 3));
        Assert.EndsWith("the 1 waiting song is then made by itself.", WaitingSongs.NoRoomText(0, 1));
    }

    [Fact]
    public void TheApp_TakesTheSongsOnlyWithRoom_AndAfterTheSeeding()
    {
        string process = AppSource.Method(Watch(), "private async Task ProcessWaitingSongsAsync(");

        Assert.Contains("await seeding;", process);
        Assert.Contains("watchSession != session", process);
        Assert.Contains("WaitForRoom(", process);
    }

    [Fact]
    public void TheApp_SeedsOffTheWindowsThread_AndTriesTheSaveFolderFirst()
    {
        string start = AppSource.Method(Watch(), "private void StartWatching(");

        Assert.Contains("Task.Run(() => session.Seed(", start);
        Assert.Contains("SaveFolderMaker.TryCreate(", start);
    }
}
