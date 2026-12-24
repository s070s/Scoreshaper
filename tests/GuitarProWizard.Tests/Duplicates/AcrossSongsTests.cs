using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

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
        Assert.Equal("Same music as Part 1, saved as a - Guitar - bar 001.gp.", songA.Parts[1].Reason);
        // Song b plays the same riff two frets higher: left out, pointing to song a; its new riff stays.
        Assert.Equal([FileStatus.Skipped, FileStatus.Success], songB.Parts.Select(part => part.Status));
        Assert.StartsWith("a.gp", songB.Parts[0].SameAs);
        Assert.Equal(2, Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length);
        // The reason says where the kept riff is saved.
        Assert.Equal($"Same music as {songB.Parts[0].SameAs}, saved as a - Guitar - bar 001.gp.", songB.Parts[0].Reason);
    }

    [Fact]
    public async Task OneBarRiffs_PartLeftOutAsACopyOfAPartThatIsLeftOutToo_PointsToTheSavedFile()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        WriteSong(input, "b.gp", $"{RiffTwoFretsUp} | {OtherRiff} | {SilentBar} | {RiffTwoFretsUp} |");
        var result = await Run(input, output);

        // Part 1 of song b is song a's riff; part 3 repeats part 1, so it points to the same saved file.
        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.Equal("Part 1", songB.Parts[2].SameAs);
        Assert.Equal(songB.Parts[0].Reason, songB.Parts[2].Reason);
        Assert.EndsWith("saved as a - Guitar - bar 001.gp.", songB.Parts[2].Reason);
    }

    [Fact]
    public async Task SameMusicSong_WhenTheKeptFileIsRemovedByAcrossSongs_DoesNotNameADeletedFile()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        WriteSong(input, "b.gp", $"{Riff} |");
        WriteSong(input, "c.gp", $"{Riff} | {OtherRiff} |");
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Library.SkipSameMusic = true;
        settings.Duplicates.Keep = KeepWhichCopies.Last;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        // Keep = Last keeps song c's riff; a's file is deleted, so b must not point to it.
        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.Equal("Same music as a.gp.", songB.Reason);
        Assert.DoesNotContain(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories), path => Path.GetFileName(path).StartsWith("a ", StringComparison.Ordinal));
        string log = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.LogFileName));
        Assert.Contains("Skipped: b.gp — Same music as a.gp.", log);
    }

    [Fact]
    public async Task OneBarRiffs_KeptPartWithASkippedFirstFile_NamesAFileThatWasWritten()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        await Run(input, output, OutputFormat.GuitarProAndMidi);
        // The Guitar Pro file stays (so it is skipped next time); the MIDI file is written again.
        File.Delete(PartRegister.IndexPath(output));
        foreach (string midi in Directory.GetFiles(output, "*.mid", SearchOption.AllDirectories))
        {
            File.Delete(midi);
        }

        WriteSong(input, "b.gp", $"{RiffTwoFretsUp} |");
        var second = await Run(input, output, OutputFormat.GuitarProAndMidi);

        var songA = second.Files.Single(file => file.RelativePath == "a.gp").Parts.Single();
        var songB = second.Files.Single(file => file.RelativePath == "b.gp").Parts.Single();
        Assert.StartsWith("a - Guitar - bar 001.gp", songA.Outputs[0]);
        Assert.EndsWith("(exists, skipped)", songA.Outputs[0]);
        Assert.Equal("Same music as a.gp · Guitar Part 1, saved as a - Guitar - bar 001.mid.", songB.Reason);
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
        Assert.Equal($"Same music as {songB.Parts[0].SameAs}, saved as a - Guitar - bar 001.gp.", songB.Parts[0].Reason);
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


    private const string NewBar = ":2 5.4 9.4";

    /// <summary>Bars no other bar repeats, to make a song bigger so it starts first.</summary>
    private static string ManyBars => string.Join(" | ", Enumerable.Range(1, 12).Select(fret => $":4 0.6 {fret}.6 r r"));

    private static Task<BatchResult> RunAgain(string input, string output, Action<WizardSettings>? change = null, CancellationToken token = default)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        change?.Invoke(settings);
        return new BatchProcessor().RunAsync(settings, false, null, token);
    }

    private (string Input, string Output) Folders()
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        return (input, Path.Combine(temp.Path, "out"));
    }

    private static List<int> Frets(string path) =>
        TrackSongs.Notes(ScoreReader.LoadFile(path).Tracks[0]).Select(note => (int)note.Fret).ToList();

    [Fact]
    public async Task ChangedSong_WhoseRiffsAllMovedByOneBar_HasEveryRiffAfterOneRun()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} | {OtherRiff} |");
        await RunAgain(input, output);
        WriteSong(input, "a.gp", $"{NewBar} | {Riff} | {OtherRiff} |");

        var song = (await RunAgain(input, output)).Files.Single();

        Assert.Equal([FileStatus.Success, FileStatus.Success, FileStatus.Success], song.Parts.Select(part => part.Status));
        Assert.Equal([0, 0, 3, 0, 5, 0, 3, 0], Frets(song.Parts[1].Outputs.Single()));
        string[] index = File.ReadAllLines(PartRegister.IndexPath(output));
        Assert.Equal(3, index.Length);
        Assert.Contains(index, line => line.Contains("Part 2", StringComparison.Ordinal) && line.EndsWith("bar 002.gp", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangedSong_ARiffItNoLongerHas_IsSavedByABiggerSongThatHasIt(bool parallel)
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        WriteSong(input, "a.gp", $"{NewBar} |");
        WriteSong(input, "b.gp", $"{Riff} | {ManyBars} |");

        var result = await RunAgain(input, output, settings => settings.Run.ParallelFiles = parallel);

        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.Equal(FileStatus.Success, songB.Parts[0].Status);
        Assert.Equal([0, 0, 3, 0, 5, 0, 3, 0], Frets(songB.Parts[0].Outputs.Single()));
    }

    [Fact]
    public async Task LaterRun_ThatLeavesExistingFilesAlone_KeepsEveryLineOfTheList()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} | {OtherRiff} |");
        await RunAgain(input, output);
        string[] before = File.ReadAllLines(PartRegister.IndexPath(output));
        WriteSong(input, "a.gp", $"{NewBar} | {Riff} | {OtherRiff} |");
        WriteSong(input, "b.gp", $"{Riff} |");

        var result = await RunAgain(input, output, settings => settings.Output.IfFileExists = ExistingFileMode.Skip);

        Assert.All(before, line => Assert.Contains(line, File.ReadAllLines(PartRegister.IndexPath(output))));
        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "b.gp").Status);
    }

    [Fact]
    public async Task LaterRun_ASongThatCannotWriteItsFile_KeepsTheLineOfThatFile()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        string[] before = File.ReadAllLines(PartRegister.IndexPath(output));
        string saved = Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Single();
        WriteSong(input, "a.gp", $"{NewBar} |");
        File.SetAttributes(saved, FileAttributes.ReadOnly);

        try
        {
            await RunAgain(input, output);

            Assert.Equal(before, File.ReadAllLines(PartRegister.IndexPath(output)));
        }
        finally
        {
            File.SetAttributes(saved, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task FilesWrittenOverWithAlsoAcrossSongsOff_NoLongerCountAsSavedRiffs()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        WriteSong(input, "a.gp", $"{NewBar} | {Riff} |");
        await RunAgain(input, output, settings => settings.Duplicates.AcrossSongs = false);
        File.Delete(Path.Combine(input, "a.gp"));
        WriteSong(input, "b.gp", $"{Riff} |");

        var result = await RunAgain(input, output);

        Assert.Equal(FileStatus.Success, result.Files.Single().Parts.Single().Status);
    }

    [Fact]
    public async Task SongRenamedInCapitalsOnly_StillOwnsItsRiffs()
    {
        var (input, output) = Folders();
        WriteSong(input, "riff.gp", $"{Riff} |");
        await RunAgain(input, output);
        File.Move(Path.Combine(input, "riff.gp"), Path.Combine(input, "Riff.gp"));

        var song = (await RunAgain(input, output)).Files.Single();

        Assert.Equal(FileStatus.Success, song.Status);
        Assert.True(File.Exists(song.Parts.Single().Outputs.Single()));
    }

    [Fact]
    public async Task SharedRiff_WhenThePartOfTheFirstSongFails_IsWrittenByTheSecond()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} | {ManyBars} |");
        WriteSong(input, "b.gp", $"{Riff} | {OtherRiff} |");
        Directory.CreateDirectory(Path.Combine(output, "Guitars", "a - Guitar - bar 001.gp"));

        var result = await RunAgain(input, output, settings => settings.Run.ParallelFiles = false);

        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.Equal([FileStatus.Success, FileStatus.Success], songB.Parts.Select(part => part.Status));
        Assert.False(songB.ReplacedFiles);
        Assert.Equal(
            ["b - Guitar - bar 001.gp", "b - Guitar - bar 002.gp"],
            Directory.GetFiles(Path.Combine(output, "Guitars"), "b *.gp").Select(Path.GetFileName).Order());
    }
    private static async Task<BatchResult> Run(string input, string output, OutputFormat format = OutputFormat.GuitarPro)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = format;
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
