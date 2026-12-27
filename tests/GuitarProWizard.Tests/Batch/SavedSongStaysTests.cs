using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Of equal songs, the one an earlier run has saved stays.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SavedSongStaysTests : IDisposable
{
    private const string LongName = "Long name (ver 4).gp";

    private readonly TempFolder temp = new("savedstays");
    private readonly string input;
    private readonly string output;

    public SavedSongStaysTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, LongName), SongBytes("First"));
    }

    public void Dispose() => temp.Dispose();

    private static byte[] SongBytes(string title)
    {
        var score = TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8, 10, 12);
        score.Title = title;
        return TestSongs.ToGuitarProBytes(score);
    }

    private async Task<BatchResult> Run(bool skipsSameMusic)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        settings.Library.ExactCopies = CopyMode.Skip;
        settings.Library.SkipSameMusic = skipsSameMusic;
        return await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
    }

    private int SavedSongFiles() => Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length;

    [Fact]
    public async Task AnExactCopyWithAShorterName_LeavesTheSavedSong_UntilItsResultsAreGone()
    {
        await Run(skipsSameMusic: false);
        int saved = SavedSongFiles();
        File.Copy(Path.Combine(input, LongName), Path.Combine(input, "Short.gp"));

        var second = await Run(skipsSameMusic: false);

        var copy = second.Files.Single(file => file.RelativePath == "Short.gp");
        Assert.Equal($"Exact copy of {LongName}.", copy.Reason);
        Assert.Equal(saved, SavedSongFiles());

        Directory.Delete(output, true);
        var third = await Run(skipsSameMusic: false);

        var longSong = third.Files.Single(file => file.RelativePath == LongName);
        Assert.Equal("Exact copy of Short.gp.", longSong.Reason);
    }

    [Fact]
    public async Task SkipSameMusic_ANewFileThatSortsFirst_LeavesTheSavedSong()
    {
        await Run(skipsSameMusic: true);
        int saved = SavedSongFiles();
        File.WriteAllBytes(Path.Combine(input, "Aaa.gp"), SongBytes("Second"));

        var second = await Run(skipsSameMusic: true);

        var newSong = second.Files.Single(file => file.RelativePath == "Aaa.gp");
        Assert.StartsWith($"Same music as {LongName}", newSong.Reason);
        Assert.Equal(saved, SavedSongFiles());
    }

    [Fact]
    public async Task SkipSameMusic_WithoutEarlierResults_TheFirstByPathStays()
    {
        File.WriteAllBytes(Path.Combine(input, "Aaa.gp"), SongBytes("Second"));

        var result = await Run(skipsSameMusic: true);

        var longSong = result.Files.Single(file => file.RelativePath == LongName);
        Assert.StartsWith("Same music as Aaa.gp", longSong.Reason);
    }
}
