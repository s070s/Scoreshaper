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

    [Theory]
    [InlineData(KeepWhichCopies.First, "a.gp", "b.gp")]
    [InlineData(KeepWhichCopies.Last, "b.gp", "a.gp")]
    public async Task RemoveOff_APartThatComesBackInItsSongIsWritten_AndTheOtherSongsIsNot(KeepWhichCopies keep, string twice, string once)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        WriteSong(input, twice, $"{Riff} | {Riff} |");
        WriteSong(input, once, $"{Riff} |");

        var result = await RunKeepingRepeats(input, Path.Combine(temp.Path, "out"), keep);

        var withTwo = result.Files.Single(file => file.RelativePath == twice);
        var withOne = result.Files.Single(file => file.RelativePath == once);
        Assert.Equal([FileStatus.Success, FileStatus.Success], withTwo.Parts.Select(part => part.Status));
        Assert.Equal(FileStatus.Skipped, withOne.Parts.Single().Status);
    }

    [Fact]
    public async Task RemoveOff_SecondRunIntoTheSameFolder_WritesBothPartsOfTheSameSongAgain()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} | {Riff} |");
        await RunKeepingRepeats(input, output, KeepWhichCopies.First);
        WriteSong(input, "b.gp", $"{Riff} |");

        var result = await RunKeepingRepeats(input, output, KeepWhichCopies.First);

        var songA = result.Files.Single(file => file.RelativePath == "a.gp");
        Assert.DoesNotContain(songA.Parts, part => part.SkippedAcrossSongs);
        Assert.True(result.Files.Single(file => file.RelativePath == "b.gp").Parts.Single().SkippedAcrossSongs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatWasCutOff_HasItsRiffsInTheList(bool hasAnOlderList)
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        if (hasAnOlderList)
        {
            // A line of an older version, cut off before its line break.
            Directory.CreateDirectory(Path.Combine(output, ReportWriter.ReportsFolderName));
            File.WriteAllText(Path.Combine(output, "old.gp"), "old");
            File.WriteAllText(PartRegister.IndexPath(output), "bass\tabc\told.gp \u00b7 Part 1\told.gp");
        }

        ProcessWithoutSavingTheList(input, output, "a.gp", previewOnly: false);
        File.Delete(Path.Combine(input, "a.gp"));
        WriteSong(input, "b.gp", $"{RiffTwoFretsUp} |");

        var result = await Run(input, output);

        var part = result.Files.Single().Parts.Single();
        Assert.True(part.SkippedAcrossSongs);
        Assert.StartsWith("a.gp", part.SameAs);
    }

    [Fact]
    public void APreview_AddsNoRiffToTheList()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");

        ProcessWithoutSavingTheList(input, output, "a.gp", previewOnly: true);

        Assert.False(File.Exists(PartRegister.IndexPath(output)));
    }

    // What a run does with one song before it reaches its end, where the whole list is written.
    private static void ProcessWithoutSavingTheList(string input, string output, string name, bool previewOnly)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        var register = PartRegister.Load(output, input, match: settings.Match);
        var processor = new SongProcessor(settings, previewOnly, new HashSet<string>(StringComparer.OrdinalIgnoreCase), register);
        processor.Process(Path.Combine(input, name), name, _ => { }, CancellationToken.None);
    }

    [Fact]
    public async Task APartWithOnlyItsSheetMissing_AddsNoRiffToTheList()
    {
        string input = Path.Combine(temp.Path, "in");
        string output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        WriteSong(input, "a.gp", $"{Riff} |");
        await Run(input, output);
        File.Delete(PartRegister.IndexPath(output));
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        settings.Sheets.MakeSheets = true;
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string pdfPath = planned.Files.Single().Parts.Single().Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        using var locked = new FileStream(PartWriter.TemporaryPath(pdfPath), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(1, result.Files.Single().Parts.Single().SheetsMissing);
        string list = PartRegister.IndexPath(output);
        Assert.True(!File.Exists(list) || File.ReadAllText(list).Trim().Length == 0);
    }

    private static async Task<BatchResult> RunKeepingRepeats(string input, string output, KeepWhichCopies keep)
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Duplicates.Keep = keep;
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        return await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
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
    public async Task OneBarRiffs_ASongNameWithAnEmojiAtTheCut_IsRememberedForTheNextRun()
    {
        var (input, output) = Folders();
        WriteSong(input, new string('a', 59) + "\U0001F3B8.gp", $"{Riff} |");
        var first = await Run(input, output);
        WriteSong(input, "b.gp", $"{Riff} |");

        var second = await Run(input, output);

        Assert.Equal(FileStatus.Success, first.Files.Single().Parts.Single().Status);
        var songB = second.Files.Single(file => file.RelativePath == "b.gp").Parts.Single();
        Assert.Equal(FileStatus.Skipped, songB.Status);
        Assert.True(songB.SkippedAcrossSongs);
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

    private const string Raised = "\\tuning F4 C4 G#3 D#3 A#2 F2 ";

    /// <summary>What a run hands over about one part it saved, with the file it wrote.</summary>
    private static FileReport SavedRiff(string output, string name, string music)
    {
        string file = Path.Combine(output, name + " - 01.gp");
        Directory.CreateDirectory(output);
        File.WriteAllText(file, name);
        var report = new FileReport { RelativePath = name + ".gp" };
        report.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success, InstrumentKey = "bass", MusicKey = music, Outputs = [file] });
        return report;
    }

    [Fact]
    public void TwoRunsIntoOneSaveFolder_KeepBothRiffsInTheList_AndTheLineOfADeletedFileUnused()
    {
        string output = Path.Combine(temp.Path, "out");
        var first = PartRegister.Load(output);
        var second = PartRegister.Load(output);
        var third = PartRegister.Load(output);

        first.Save(output, [SavedRiff(output, "a", "one")]);
        second.Save(output, [SavedRiff(output, "b", "two")]);

        Assert.Equal(2, IndexLines(output).Length);
        File.Delete(Path.Combine(output, "a - 01.gp"));
        third.Save(output, [SavedRiff(output, "c", "three")]);
        Assert.Equal(["b - 01.gp", "c - 01.gp", "a - 01.gp"], IndexLines(output).Select(line => line.Split('\t')[^1]));
        var later = PartRegister.Load(output);
        Assert.Equal("", later.EarlierRunFile("bass", "one"));
        later.Save(output, [SavedRiff(output, "d", "one")]);
        Assert.EndsWith("d - 01.gp", Assert.Single(IndexLines(output), line => line.Contains("\tone\t", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Equal(3, IndexLines(output).Length);
    }

    [Fact]
    public void ListOfRiffs_WhileTheSaveFolderIsAway_KeepsEveryLine()
    {
        string output = Path.Combine(temp.Path, "out");
        PartRegister.Load(output).Save(output, [SavedRiff(output, "a", "one"), SavedRiff(output, "b", "two"), SavedRiff(output, "c", "three")]);
        File.Delete(Path.Combine(output, "c - 01.gp"));

        var register = PartRegister.Load(output, "", file => !file.EndsWith("c - 01.gp", StringComparison.Ordinal), _ => false);

        Assert.NotEqual("", register.EarlierRunFile("bass", "three"));
        register.Save(output, []);
        Assert.Equal(3, IndexLines(output).Length);
    }

    // A list with riff one, and the list another PC left beside it with riff two.
    private (string Output, string OtherList) TwoLists()
    {
        string output = Path.Combine(temp.Path, "out");
        PartRegister.Load(output).Save(output, [SavedRiff(output, "a", "one"), SavedRiff(output, "b", "two")]);
        string[] lines = IndexLines(output);
        string otherList = Path.Combine(output, "_reports", "part-index-LAPTOP.tsv");
        File.WriteAllLines(PartRegister.IndexPath(output), [lines[0]]);
        File.WriteAllLines(otherList, [lines[1]]);
        return (output, otherList);
    }

    [Fact]
    public void ASecondListBesideTheList_CountsAndIsJoinedIntoIt()
    {
        var (output, otherList) = TwoLists();

        var register = PartRegister.Load(output);

        Assert.NotEqual("", register.EarlierRunFile("bass", "one"));
        Assert.NotEqual("", register.EarlierRunFile("bass", "two"));
        register.Save(output, []);
        Assert.Equal(2, IndexLines(output).Length);
        Assert.False(File.Exists(otherList));
    }

    [Fact]
    public void ASecondList_StaysWhenTheListCannotBeSaved()
    {
        var (output, otherList) = TwoLists();
        var register = PartRegister.Load(output);

        using (new FileStream(PartRegister.IndexPath(output), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<Exception>(() => register.Save(output, []));
        }

        Assert.Single(IndexLines(output));
        Assert.True(File.Exists(otherList));
    }

    [Fact]
    public void AListFromSomewhereElse_IsOnlyFollowedInsideTheSaveFolder()
    {
        string output = Path.Combine(temp.Path, "out");
        var inside = SavedRiff(output, "a", "one");
        string outside = Path.Combine(temp.Path, "outside.gp");
        File.WriteAllText(outside, "x");
        string[] files = ["a - 01.gp", outside, @"\\localhost\nothing\riff.gp", @"..\outside.gp"];
        Directory.CreateDirectory(Path.GetDirectoryName(PartRegister.IndexPath(output))!);
        File.WriteAllLines(PartRegister.IndexPath(output), files.Select((file, number) => $"2|notes and rhythm,same pitch|bass\tm{number}\told.gp \u00b7 Part 1\t{file}"));

        var register = PartRegister.Load(output);

        Assert.Equal(inside.Parts[0].Outputs[0], register.EarlierRunFile("bass", "m0"));
        Assert.All(Enumerable.Range(1, files.Length - 1), number => Assert.Equal("", register.EarlierRunFile("bass", $"m{number}")));
    }

    private static string[] IndexLines(string output) => File.ReadAllLines(PartRegister.IndexPath(output));

    private static Task<BatchResult> RunComparing(string input, string output, CompareMode compare, bool transposed = false, bool octaves = false) =>
        RunAgain(input, output, settings =>
        {
            settings.Match.Compare = compare;
            settings.Match.TransposedCopiesMatch = transposed;
            settings.Match.OctaveCopiesMatch = octaves;
        });

    [Fact]
    public async Task ListOfRiffs_AfterAChangeOfMatchBy_SaysSoAndFindsTheOldRiffsAgainWhenChangedBack()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunComparing(input, output, CompareMode.Exact);
        string[] before = IndexLines(output);
        Replace(input, "a.gp", "b.gp", $"{Riff} |");

        var changed = await RunComparing(input, output, CompareMode.NotesAndRhythm);

        Assert.Equal(FileStatus.Success, changed.Files.Single().Status);
        Assert.Contains(PartRegister.OtherSettingsNotice, changed.Notices);
        Assert.All(before, line => Assert.Contains(line, IndexLines(output)));
        Replace(input, "b.gp", "c.gp", $"{Riff} |");
        var back = await RunComparing(input, output, CompareMode.Exact);
        Assert.StartsWith("a.gp", back.Files.Single().Parts.Single().SameAs);
    }

    [Fact]
    public async Task ListOfRiffs_OctavesChangedWhileTransposedIsOn_StillCounts()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunComparing(input, output, CompareMode.Exact, transposed: true);
        Replace(input, "a.gp", "b.gp", $"{Riff} |");

        var same = await RunComparing(input, output, CompareMode.Exact, transposed: true);
        var octaves = await RunComparing(input, output, CompareMode.Exact, transposed: true, octaves: true);

        Assert.DoesNotContain(PartRegister.OtherSettingsNotice, same.Notices);
        Assert.DoesNotContain(PartRegister.OtherSettingsNotice, octaves.Notices);
        Assert.True(octaves.Files.Single().Parts.Single().SkippedAcrossSongs);
    }

    [Fact]
    public async Task ListOfRiffs_ALineWithoutTheMarkOfTheSettings_IsOfAnOlderVersion()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        string[] unmarked = [.. IndexLines(output).Select(line => "2|" + line[(line.LastIndexOf('|', line.IndexOf('\t')) + 1)..])];
        File.WriteAllLines(PartRegister.IndexPath(output), unmarked);
        Replace(input, "a.gp", "b.gp", $"{Riff} |");

        var result = await RunAgain(input, output);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.DoesNotContain(PartRegister.OtherSettingsNotice, result.Notices);
        Assert.Contains(unmarked[0], IndexLines(output));
    }

    private static string[] RiffFiles(string output) => Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories);

    private static void Replace(string input, string oldName, string newName, string bars)
    {
        File.Delete(Path.Combine(input, oldName));
        WriteSong(input, newName, bars);
    }

    [Fact]
    public async Task ListOfRiffs_OnlyLinesOfThisVersionCount_AndTheOthersStay()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} | {OtherRiff} | {NewBar} |");
        await RunAgain(input, output);
        string[] lines = IndexLines(output);
        Assert.All(lines, line => Assert.StartsWith("2|", line));
        // Line 1 as version 2.10.0 wrote it (no version), line 3 as a later version would.
        string[] changed = [lines[0][2..], lines[1], "3|" + lines[2][2..]];
        File.WriteAllLines(PartRegister.IndexPath(output), changed);
        Replace(input, "a.gp", "b.gp", $"{Riff} | {OtherRiff} | {NewBar} |");

        var song = (await RunAgain(input, output)).Files.Single();

        Assert.Equal([FileStatus.Success, FileStatus.Skipped, FileStatus.Success], song.Parts.Select(part => part.Status));
        string[] after = IndexLines(output);
        Assert.Contains(changed[0], after);
        Assert.Contains(changed[1], after);
        Assert.Contains(changed[2], after);
        // 2.10.0 reads every line with four columns, so it keeps the lines of this version.
        Assert.All(after, line => Assert.Equal(4, line.Split('\t').Length));
    }

    [Fact]
    public async Task ListOfAnOlderVersion_LosesOnlyTheLinesWhoseFileThisRunWrote()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        File.WriteAllLines(PartRegister.IndexPath(output), IndexLines(output).Select(line => line[2..]).ToList());

        var result = await RunAgain(input, output);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.StartsWith("2|", Assert.Single(IndexLines(output)));
    }

    [Theory]
    [InlineData(KeepWhichCopies.First)]
    [InlineData(KeepWhichCopies.Last)]
    public async Task SongSavedUnderAnotherEnding_ReplacesItsOwnRiffs(KeepWhichCopies keep)
    {
        var (input, output) = Folders();
        WriteSong(input, "Song.gp5", $"{Riff} | {OtherRiff} |");
        await RunAgain(input, output, settings => settings.Duplicates.Keep = keep);
        Replace(input, "Song.gp5", "Song.gp", $"{Raised}{Riff} | {OtherRiff} |");
        WriteSong(input, "a.gp", $"{Riff} |");

        var skipping = await RunAgain(input, output, settings =>
        {
            settings.Duplicates.Keep = keep;
            settings.Output.IfFileExists = ExistingFileMode.Skip;
        });
        Assert.Contains(skipping.Notices, notice => notice.Contains("files already exist", StringComparison.Ordinal));

        var result = await RunAgain(input, output, settings => settings.Duplicates.Keep = keep);

        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "a.gp").Status);
        string[] files = RiffFiles(output);
        Assert.Equal(2, files.Length);
        // The highest string of the new tuning is F4 (65), of the old one E4 (64).
        Assert.All(files, path => Assert.Equal(65, ScoreReader.LoadFile(path).Tracks[0].Staves[0].StringTuning.Tunings[0]));
        Assert.All(IndexLines(output), line => Assert.Contains("\tSong.gp · ", line));
    }

    [Theory]
    [InlineData(KeepWhichCopies.First)]
    [InlineData(KeepWhichCopies.Last)]
    public async Task SongWithARenamedTrack_WritesItsRiffsUnderTheNewName(KeepWhichCopies keep)
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output, settings => settings.Duplicates.Keep = keep);
        var renamed = TestSongs.FromAlphaTex($"\\track \"Lead\" {Riff} |");
        File.WriteAllBytes(Path.Combine(input, "a.gp"), TestSongs.ToGuitarProBytes(renamed));
        WriteSong(input, "b.gp", $"{Riff} |");

        var result = await RunAgain(input, output, settings => settings.Duplicates.Keep = keep);

        var songA = result.Files.Single(file => file.RelativePath == "a.gp");
        Assert.Equal(FileStatus.Success, songA.Status);
        Assert.Contains("Lead", Path.GetFileName(songA.Parts.Single().Outputs.Single()), StringComparison.Ordinal);
        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "b.gp").Status);
        Assert.Contains("Lead Part 1", Assert.Single(IndexLines(output)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SongBesideItsOtherEnding_DoesNotTakeOverItsRiffs()
    {
        var (input, output) = Folders();
        WriteSong(input, "Song.gp5", $"{Riff} |");
        await RunAgain(input, output);
        WriteSong(input, "Song.gp", $"{Riff} |");

        var result = await RunAgain(input, output);

        var added = result.Files.Single(file => file.RelativePath == "Song.gp");
        Assert.StartsWith("Song.gp5", added.Parts.Single().SameAs);
    }

    [Fact]
    public async Task RiffsOfASongThatIsGone_AreNotWrittenAgain_AndTheNoticeSaysWhatToDo()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        Replace(input, "a.gp", "z.gp", $"{Riff} |");

        var result = await RunAgain(input, output);

        Assert.Single(RiffFiles(output));
        Assert.Contains(result.Notices, notice => notice.Contains("under a new name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task KeepLast_NeverDeletesTheListedFileThatItsOwnSongWroteAgain()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output);
        string saved = RiffFiles(output).Single();
        WriteSong(input, "b.gp", $"{Riff} |");

        var result = await RunAgain(input, output, settings => settings.Duplicates.Keep = KeepWhichCopies.Last);

        Assert.True(File.Exists(saved));
        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "b.gp").Status);
    }

    [Fact]
    public async Task KeepLast_NeverDeletesTheListedFileThatARenamedSongWrote()
    {
        var (input, output) = Folders();
        static void ShortNames(WizardSettings settings)
        {
            settings.Duplicates.Keep = KeepWhichCopies.Last;
            settings.Output.FileNameTemplate = "{track} - bar {start:000}";
        }

        WriteSong(input, "a.gp", $"{Riff} |");
        await RunAgain(input, output, ShortNames);
        string saved = RiffFiles(output).Single();
        Replace(input, "a.gp", "c.gp", $"{Riff} |");

        await RunAgain(input, output, ShortNames);

        Assert.True(File.Exists(saved));
        Assert.Contains("\tc.gp · ", Assert.Single(IndexLines(output)));
    }

    [Fact]
    public async Task SilentTrack_DoesNotMakeASecondPartOfTheSameMusic()
    {
        var (input, output) = Folders();
        static void Together(WizardSettings settings) => settings.Tracks.OutputFiles = OutputFilesMode.AllTogether;
        WriteSong(input, "a.gp", $"{Riff} |");
        WriteSong(input, "b.gp", $"{Riff} | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :1 r |");

        var result = await RunAgain(input, output, Together);

        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "b.gp").Status);
    }

    private static string[] RiffFileNames(string output) => RiffFiles(output).Select(path => Path.GetFileName(path)).Order().ToArray();

    private static void KeepCopies(WizardSettings settings, KeepWhichCopies keep, int copies)
    {
        settings.Duplicates.Keep = keep;
        settings.Duplicates.CopiesToKeep = copies;
        settings.Run.ParallelFiles = false;
    }

    [Fact]
    public async Task KeepLastTwoCopies_RunAgainWithOverwrite_KeepsTheSameFiles()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        WriteSong(input, "b.gp", $"{Riff} |");
        WriteSong(input, "c.gp", $"{Riff} |");
        await RunAgain(input, output, settings => KeepCopies(settings, KeepWhichCopies.Last, 2));
        string[] firstFiles = RiffFileNames(output);

        var second = await RunAgain(input, output, settings => KeepCopies(settings, KeepWhichCopies.Last, 2));

        Assert.Equal(["b - Guitar - bar 001.gp", "c - Guitar - bar 001.gp"], firstFiles);
        Assert.Equal(firstFiles, RiffFileNames(output));
        // The file of the left-out repeat is gone: it is neither an old file nor the user's own.
        Assert.All(second.Files, file => Assert.Empty(file.Warnings));
        var saved = SavedResults.Read(output);
        Assert.All(RiffFiles(output), path => Assert.True(saved.IsUntouched(path), path));
    }

    [Theory]
    [InlineData(KeepWhichCopies.First, 2, "a.gp")]
    [InlineData(KeepWhichCopies.Last, 1, "c.gp")]
    public async Task SongAddedLater_TheWantedNumberOfCopiesStays_AndTheListNamesOne(KeepWhichCopies keep, int copies, string added)
    {
        var (input, output) = Folders();
        WriteSong(input, "b.gp", $"{Riff} |");
        if (copies == 2)
        {
            WriteSong(input, "bb.gp", $"{Riff} |");
        }

        await RunAgain(input, output, settings => KeepCopies(settings, keep, copies));
        WriteSong(input, added, $"{Riff} |");

        await RunAgain(input, output, settings => KeepCopies(settings, keep, copies));

        Assert.Equal(copies, RiffFiles(output).Length);
        string listed = IndexLines(output).Single().Split('\t')[3];
        Assert.True(File.Exists(Path.Combine(output, listed)), listed);
    }

    [Fact]
    public async Task ListOfRiffs_ANameWithHalfAnEmoji_IsStillSaved()
    {
        var (input, output) = Folders();
        WriteSong(input, "a.gp", $"{Riff} |");
        var result = await RunAgain(input, output);
        result.Files.Single().RelativePath = "a\uD83D.gp";

        PartRegister.Load(output).Save(output, result.Files);

        Assert.Single(IndexLines(output));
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

    [Fact]
    public async Task OneBarRiffs_AStraightAndASwungRiff_AreBothWritten()
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        WriteSong(input, "straight.gp", $"{Riff} |");
        WriteSong(input, "swung.gp", $"\\tf t8 {Riff} |");

        var result = await RunKeepingRepeats(input, Path.Combine(temp.Path, "out"), KeepWhichCopies.First);

        Assert.Equal([FileStatus.Success, FileStatus.Success], result.Files.Select(file => file.Parts.Single().Status));
    }
}
