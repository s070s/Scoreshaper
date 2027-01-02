using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The Demo's Process saves 5 songs in total, over all runs and folders (owner, 2027-01-01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DemoTotalTests : IDisposable
{
    private readonly TempFolder temp = new("demototal");

    public void Dispose() => temp.Dispose();

    private DemoSongCount Count => new(Path.Combine(temp.Path, "count"), isDemo: true);

    private string SongsFolder(string name = "in")
    {
        string folder = Path.Combine(temp.Path, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void AddSongs(string folder, params int[] numbers)
    {
        foreach (int number in numbers)
        {
            File.WriteAllBytes(Path.Combine(folder, $"s{number}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(number, 1, 2, 3)));
        }
    }

    private async Task<BatchResult> Process(string songsFolder, string saveFolder = "out", string preset = "Every 4 bars", Action<WizardSettings>? change = null)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = songsFolder;
        settings.Output.OutputFolder = Path.Combine(temp.Path, saveFolder);
        change?.Invoke(settings);
        return await new BatchProcessor(demoSongs: Count).RunAsync(settings, false, null, CancellationToken.None);
    }

    private static string DemoNotice(BatchResult result) => Assert.Single(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));

    private static List<string> LeftOut(BatchResult result) =>
        [.. result.Files.Where(file => file.Reason.StartsWith(BatchProcessor.OverTheLimitStart, StringComparison.Ordinal)).Select(file => file.RelativePath)];

    [Fact]
    public async Task TwoRunsOfThreeNewSongs_SaveThreeAndThenTwo()
    {
        AddSongs(SongsFolder("one"), 1, 2, 3);
        AddSongs(SongsFolder("two"), 4, 5, 6);

        var first = await Process(SongsFolder("one"), "out1");
        var second = await Process(SongsFolder("two"), "out2");

        Assert.Equal((3, 2), (first.Successful, second.Successful));
        Assert.DoesNotContain(first.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Equal(["s6.gp"], LeftOut(second));
        Assert.Equal(
            "Demo version: 2 songs saved; 1 not tried because of the Demo limit (5 of 5 songs used). You can process the songs you used again as often as you like. " +
            "The full version (one payment, free updates, 14-day refund) processes every song: https://s070s.itch.io/scoreshaper",
            DemoNotice(second));
        Assert.Equal(NoticeAction.Buy, second.ActionOf(DemoNotice(second)));
    }

    [Fact]
    public async Task TheFiveSongs_AreMadeAgainWithAnotherPreset_AlsoUnderAnotherName()
    {
        string songs = SongsFolder();
        AddSongs(songs, 1, 2, 3, 4, 5);
        await Process(songs);
        File.Move(Path.Combine(songs, "s1.gp"), Path.Combine(songs, "zz renamed.gp"));
        AddSongs(songs, 0);

        var again = await Process(songs, "other", "Every 8 bars");

        Assert.Equal(5, again.Successful);
        Assert.Equal(["s0.gp"], LeftOut(again));
        Assert.Equal(5, Count.Read().Used);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithNoPlaceAndNoKnownSong_NothingStarts(bool movesCopies)
    {
        AddSongs(SongsFolder(), 1, 2, 3, 4, 5);
        await Process(SongsFolder());
        string other = SongsFolder("other");
        AddSongs(other, 6);
        File.Copy(Path.Combine(other, "s6.gp"), Path.Combine(other, "s6 (2).gp"));

        var result = await Process(other, "other-out", change: settings => settings.Library.ExactCopies = movesCopies ? CopyMode.RecycleBin : CopyMode.Skip);

        Assert.Equal(2, LeftOut(result).Count);
        Assert.Equal(2, Directory.GetFiles(other).Length);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "other-out")));
        Assert.StartsWith("Demo version: the 5 songs of the Demo are used, and none of them is in this songs folder, so nothing was made. The full version", DemoNotice(result), StringComparison.Ordinal);
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("out of the songs folder", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASongThatSavesNothing_TakesNoPlace()
    {
        string songs = SongsFolder();
        AddSongs(songs, 1);
        File.WriteAllText(Path.Combine(songs, "a damaged.gp"), "not a guitar pro file");
        await Process(songs);
        Assert.Equal(1, Count.Read().Used);

        await Process(songs, "out2", change: settings => settings.Library.MinimumTempo = 400);

        Assert.Equal(1, Count.Read().Used);
    }

    [Fact]
    public async Task ExactCopiesInTheFolder_ShareOnePlace()
    {
        string songs = SongsFolder();
        AddSongs(songs, 1, 2, 3, 4, 5);
        File.Copy(Path.Combine(songs, "s1.gp"), Path.Combine(songs, "s1b.gp"));
        File.Copy(Path.Combine(songs, "s1.gp"), Path.Combine(songs, "z.gp"));

        var result = await Process(songs, change: settings => settings.Library.ExactCopies = CopyMode.Keep);

        Assert.Equal(7, result.Successful);
        Assert.Equal(5, Count.Read().Used);
    }

    [Fact]
    public async Task ACountThatIsLocked_StopsTheRun_AndNothingIsSaved()
    {
        string songs = SongsFolder();
        AddSongs(songs, 1, 2);
        await Process(songs);
        AddSongs(songs, 3);
        using var held = new FileStream(Path.Combine(temp.Path, "count", DemoSongCount.FileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = await Process(songs, "out2");

        Assert.Equal((0, 3), (result.Successful, result.Cancelled));
        Assert.Contains(result.Notices, notice => notice.StartsWith($"The run stopped: {Count.Problem}", StringComparison.Ordinal));
        Assert.Empty(Directory.Exists(Path.Combine(temp.Path, "out2")) ? Directory.GetFiles(Path.Combine(temp.Path, "out2"), "*.gp", SearchOption.AllDirectories) : []);
    }

    [Fact]
    public async Task ACountThatCannotBeWritten_IsTheOnlyReasonTheRunGives()
    {
        string songs = SongsFolder();
        AddSongs(songs, 1, 2, 3, 4, 5, 6, 7);
        // A folder with the name of the list: reading finds no list, and writing fails at the first song.
        Directory.CreateDirectory(Path.Combine(temp.Path, "count", DemoSongCount.FileName));

        var result = await Process(songs);

        Assert.Equal(0, result.Successful);
        Assert.Single(result.Notices, notice => notice.StartsWith($"The run stopped: {Count.Problem}", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Empty(LeftOut(result));
    }

    [Fact]
    public async Task TwoWindowsAtOnce_SaveNoMoreThanThePlaces()
    {
        AddSongs(SongsFolder("one"), 1, 2, 3, 4, 5);
        AddSongs(SongsFolder("two"), 6, 7, 8, 9, 10);

        var results = await Task.WhenAll(Process(SongsFolder("one"), "out1"), Process(SongsFolder("two"), "out2"));

        Assert.Equal(5, results.Sum(result => result.Successful));
        Assert.Equal(5, Count.Read().Used);
    }
}
