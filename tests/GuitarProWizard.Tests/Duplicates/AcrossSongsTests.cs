using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Duplicates;

/// <summary>"Also across songs" and the preset "1-bar riffs, each once in all songs".</summary>
public sealed class AcrossSongsTests : IDisposable
{
    private const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
    private const string RiffTwoFretsUp = ":8 2.6 2.6 5.6 2.6 7.6 2.6 5.6 2.6";
    private const string OtherRiff = ":4 0.5 2.5 3.5 2.5";
    private const string SilentBar = ":1 r";

    private readonly TempFolder temp = new("across-songs");

    public void Dispose() => temp.Dispose();

    [Fact]
    public void MusicKey_SameRiffInAnotherKey_IsTheSameOnlyWhenTransposedCopiesMatch()
    {
        var transposed = new MatchSettings { Compare = CompareMode.Exact, TransposedCopiesMatch = true };
        var octaveOnly = new MatchSettings { Compare = CompareMode.Exact, OctaveCopiesMatch = true };

        Assert.Equal(KeyOf(Riff, transposed), KeyOf(RiffTwoFretsUp, transposed));
        Assert.NotEqual(KeyOf(Riff, octaveOnly), KeyOf(RiffTwoFretsUp, octaveOnly));
        Assert.NotEqual(KeyOf(Riff, transposed), KeyOf(OtherRiff, transposed));
    }

    [Fact]
    public void MusicKey_RiffAnOctaveHigher_IsTheSameWithOctaveCopies()
    {
        var octaveOnly = new MatchSettings { Compare = CompareMode.Exact, OctaveCopiesMatch = true };

        // Fret 12 on every note is the same riff one octave up.
        Assert.Equal(KeyOf(Riff, octaveOnly), KeyOf(":8 12.6 12.6 15.6 12.6 17.6 12.6 15.6 12.6", octaveOnly));
    }

    [Fact]
    public async Task OneBarRiffs_SameRiffInTwoSongs_IsWrittenOnce()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} | {SilentBar} | {Riff} |");
        WriteSong(input, "b.gp", $"{RiffTwoFretsUp} | {OtherRiff} |");
        var result = await Run(input, output);

        var songA = result.Files.Single(file => file.RelativePath == "a.gp");
        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        // The silent bar is no part at all; the riff's repeat inside song a is left out there.
        Assert.Equal([FileStatus.Success, FileStatus.Skipped], songA.Parts.Select(part => part.Status));
        Assert.Equal("Part 1", songA.Parts[1].SameAs);
        // Song b plays the same riff two frets higher: left out, pointing to song a; its new riff stays.
        Assert.Equal([FileStatus.Skipped, FileStatus.Success], songB.Parts.Select(part => part.Status));
        Assert.StartsWith("a.gp", songB.Parts[0].SameAs);
        Assert.Equal(2, Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task OneBarRiffs_LaterRun_RemembersTheRiffsOfEarlierRuns()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        var first = await Run(input, output);
        WriteSong(input, "b.gp", $"{RiffTwoFretsUp} | {OtherRiff} |");

        var second = await Run(input, output);

        // Song a again: its riff file is already there, so it is "exists", not a copy of itself.
        Assert.Equal(FileStatus.Success, first.Files.Single().Parts.Single().Status);
        var songA = second.Files.Single(file => file.RelativePath == "a.gp").Parts.Single();
        Assert.Equal(FileStatus.Skipped, songA.Status);
        Assert.False(songA.SkippedAcrossSongs);
        // Song b's first riff was kept by the first run.
        var songB = second.Files.Single(file => file.RelativePath == "b.gp");
        Assert.StartsWith("a.gp", songB.Parts[0].SameAs);
        Assert.Equal(FileStatus.Success, songB.Parts[1].Status);
        Assert.True(File.Exists(PartRegister.IndexPath(output)));
    }

    [Fact]
    public async Task OneBarRiffs_FilesGoIntoAFolderPerInstrument()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} | {OtherRiff} |");

        await Run(input, output);

        var files = Directory.GetFiles(Path.Combine(output, "Guitars"), "*.gp");
        Assert.Equal(["a - Guitar - bar 001.gp", "a - Guitar - bar 002.gp"], files.Select(Path.GetFileName).Order());
    }

    private static async Task<BatchResult> Run(string input, string output)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
    }

    private static string KeyOf(string bar, MatchSettings match)
    {
        var score = TestSongs.FromAlphaTex($"{bar} |");
        var music = MusicReader.Read(score, [0], match.Compare);
        return PartFingerprint.MusicKey(music, [0], score, match);
    }

    private static void WriteSong(string folder, string name, string bars) =>
        File.WriteAllBytes(Path.Combine(folder, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {bars}")));
}
