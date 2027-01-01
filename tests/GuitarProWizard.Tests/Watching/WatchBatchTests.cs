using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Watching;

/// <summary>Batches started by the watch folder: a changed song writes its files again, one report folder for the session.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class WatchBatchTests : IDisposable
{
    private const string FirstTab = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |";
    private const string FourBarTab = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |";
    /// <summary>A template without {song}: two songs with the same title get the same file names.</summary>
    private const string TitleOnlyTemplate = "{title} - {part:00}";
    private const string ChangedTab = "\\title \"Scale\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";
    private const string OtherTab = "\\title \"Riff\" . :4 0.6 2.6 3.6 5.6 |";

    private readonly TempFolder temp = new("watch-batch");
    private readonly string input;
    private readonly string output;

    public WatchBatchTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void WriteSong(string name, string alphaTex)
    {
        string path = Path.Combine(input, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
    }

    private WizardSettings Settings()
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private WizardSettings WatchSettings()
    {
        var settings = Settings();
        WatchBatch.Apply(settings);
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings, IReadOnlyCollection<string>? onlyFiles = null, WatchSession? session = null) =>
        new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, onlyFiles, session);

    private string[] SavedSongs() =>
        Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories)
            .Where(path => !path.Contains(ReportWriter.ReportsFolderName)).Order().ToArray();

    [Fact]
    public async Task WatchBatch_ChangedSong_ReplacesItsOwnFilesAndLeavesOtherSongsAlone()
    {
        WriteSong("Scale.gp", FirstTab);
        WriteSong("Riff.gp", OtherTab);
        var firstRun = await Run(Settings());
        string scalePath = SavedSongs().Single(path => path.Contains("Scale"));
        string riffPath = SavedSongs().Single(path => path.Contains("Riff"));
        byte[] scaleBefore = File.ReadAllBytes(scalePath);
        byte[] riffBefore = File.ReadAllBytes(riffPath);
        var session = new WatchSession();
        session.Seed(firstRun.Files, input, output);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"], session);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.True(song.ReplacedFiles);
        Assert.NotEqual(scaleBefore, File.ReadAllBytes(scalePath));
        Assert.Equal(riffBefore, File.ReadAllBytes(riffPath));
        Assert.Equal(2, SavedSongs().Length);
    }

    [Fact]
    public async Task WatchBatch_SongMadeInAnEarlierSitting_ReplacesItsOwnUnchangedFiles()
    {
        WriteSong("Scale.gp", FirstTab);
        await Run(Settings());
        byte[] before = File.ReadAllBytes(SavedSongs().Single());

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"], new WatchSession());

        Assert.True(result.Files.Single().ReplacedFiles);
        Assert.NotEqual(before, File.ReadAllBytes(SavedSongs().Single()));
    }

    [Fact]
    public async Task WatchBatch_RenamedSong_IsSaidToBeGoneAndKeepsItsFiles()
    {
        WriteSong("Scale.gp", FirstTab);
        var session = new WatchSession();
        await Run(WatchSettings(), ["Scale.gp"], session);
        string made = SavedSongs().Single();
        File.Move(Path.Combine(input, "Scale.gp"), Path.Combine(input, "Renamed.gp"));

        var result = await Run(WatchSettings(), ["Renamed.gp"], session);

        Assert.Contains(WatchBatch.GoneSongLine("Scale.gp", 1), result.Notices);
        Assert.True(File.Exists(made));
    }

    [Fact]
    public async Task WatchBatch_SongInUse_SaysThatItIsMadeByItself()
    {
        WriteSong("Scale.gp", FirstTab);
        using var holder = new FileStream(Path.Combine(input, "Scale.gp"), FileMode.Open, FileAccess.Read, FileShare.None);

        var result = await Run(WatchSettings(), ["Scale.gp"], new WatchSession());

        var song = result.Files.Single();
        Assert.True(song.CouldNotBeReadNow);
        Assert.Equal(ReadFailures.ForWatch(ReadFailures.InUse("Scale.gp")), song.Reason);
        Assert.EndsWith("It is made by itself as soon as it can be read.", song.Reason);
    }

    [Fact]
    public async Task WatchBatch_DamagedSong_IsNotTriedAgain()
    {
        File.WriteAllBytes(Path.Combine(input, "Broken.gp"), [1, 2, 3]);

        var result = await Run(WatchSettings(), ["Broken.gp"], new WatchSession());

        Assert.False(result.Files.Single().CouldNotBeReadNow);
        Assert.Equal(FileStatus.Failed, result.Files.Single().Status);
    }

    /// <summary>What a run that was cut off (power cut, forced close) leaves: the list of written files without report.csv and log.txt.</summary>
    private static void CutOff(BatchResult run)
    {
        File.Delete(Path.Combine(run.ReportFolder, ReportWriter.ReportFileName));
        File.Delete(Path.Combine(run.ReportFolder, ReportWriter.LogFileName));
    }

    [Fact]
    public async Task WatchBatch_SongOfARunThatWasCutOff_ReplacesItsUnchangedFiles()
    {
        WriteSong("Scale.gp", FirstTab);
        CutOff(await Run(Settings()));

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"], new WatchSession());

        Assert.True(result.Files.Single().ReplacedFiles);
    }

    [Fact]
    public async Task DeleteResults_AfterARunThatWasCutOff_RemovesItsFilesAndKeepsTheUsers()
    {
        WriteSong("Scale.gp", FirstTab);
        CutOff(await Run(Settings()));
        string made = SavedSongs().Single();
        string own = Path.Combine(output, "notes.txt");
        File.WriteAllText(own, "mine");

        OutputCleaner.Clean(OutputCleaner.Plan(output, input), group =>
        {
            foreach (string path in group)
            {
                File.Delete(path);
            }

            return "";
        }, path =>
        {
            File.Delete(path);
            return "";
        });

        Assert.False(File.Exists(made));
        Assert.True(File.Exists(own));
    }

    /// <summary>Saves a file again, as the user does in the Editor.</summary>
    private static byte[] Edit(string path)
    {
        byte[] edited = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(OtherTab));
        File.WriteAllBytes(path, edited);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        return edited;
    }

    /// <summary>What a run of 2.10.0 or older leaves: the report without the list of written files.</summary>
    private void RemoveTheLists()
    {
        foreach (string list in Directory.GetFiles(output, WrittenLines.FileName, SearchOption.AllDirectories))
        {
            File.Delete(list);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WatchBatch_AFileNoReportNames_OrOneChangedLater_IsNotTouched(bool overwrite)
    {
        var settings = Settings();
        settings.Output.IfFileExists = overwrite ? ExistingFileMode.Overwrite : ExistingFileMode.Skip;
        WriteSong("Scale.gp", FirstTab);
        await Run(settings);
        byte[] edited = Edit(SavedSongs().Single());

        WriteSong("Scale.gp", ChangedTab);
        WatchBatch.Apply(settings);
        var result = await Run(settings, ["Scale.gp"], new WatchSession());

        Assert.Equal(edited, File.ReadAllBytes(SavedSongs().Single()));
        AssertKeptAsTheUsersOwn(result);
    }

    private static void AssertKeptAsTheUsersOwn(BatchResult result)
    {
        Assert.Contains(result.Files.Single().Warnings, warning => warning.StartsWith("Not made by ScoreShaper, or changed since, so kept: ", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("choose \"Overwrite\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WatchBatch_AFileNoReportNames_IsNotTouched(bool overwrite)
    {
        var settings = Settings();
        settings.Output.IfFileExists = overwrite ? ExistingFileMode.Overwrite : ExistingFileMode.Skip;
        WriteSong("Scale.gp", FirstTab);
        await Run(settings);
        // Without its reports the file is one no report names.
        Directory.Delete(Path.Combine(output, ReportWriter.ReportsFolderName), recursive: true);
        byte[] before = File.ReadAllBytes(SavedSongs().Single());

        WriteSong("Scale.gp", ChangedTab);
        WatchBatch.Apply(settings);
        var result = await Run(settings, ["Scale.gp"], new WatchSession());

        Assert.Equal(before, File.ReadAllBytes(SavedSongs().Single()));
        AssertKeptAsTheUsersOwn(result);
    }

    [Fact]
    public async Task WatchBatch_AnEditedPartKeptByDeleteResults_IsNotWrittenOverLater()
    {
        var settings = Settings();
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        WriteSong("Scale.gp", FirstTab);
        await Run(settings);
        string saved = SavedSongs().Single();
        byte[] edited = Edit(saved);
        OutputCleaner.Clean(OutputCleaner.Plan(output, input), MoveAway, path => MoveAway([path]));
        Assert.False(Directory.Exists(Path.Combine(output, ReportWriter.ReportsFolderName)));

        WriteSong("Scale.gp", ChangedTab);
        WatchBatch.Apply(settings);
        var result = await Run(settings, ["Scale.gp"], new WatchSession());

        Assert.Equal(edited, File.ReadAllBytes(saved));
        AssertKeptAsTheUsersOwn(result);
    }

    /// <summary>Stands in for the Recycle Bin, so the tests never put files in the real one.</summary>
    private static string MoveAway(IReadOnlyList<string> paths)
    {
        foreach (string path in paths)
        {
            File.Delete(path);
        }

        return "";
    }

    [Fact]
    public async Task WatchBatch_AReportWithoutTheList_GivesNoOwnFiles()
    {
        WriteSong("Scale.gp", FirstTab);
        await Run(Settings());
        byte[] before = File.ReadAllBytes(SavedSongs().Single());
        RemoveTheLists();

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"], new WatchSession());

        Assert.Equal(FileStatus.Skipped, result.Files.Single().Status);
        Assert.Equal(before, File.ReadAllBytes(SavedSongs().Single()));
    }

    [Fact]
    public async Task WatchBatch_AfterACutOffRun_RenewsTheUnchangedFiles_AlsoWhenTheirTimeMoved()
    {
        WriteSong("Scale.gp", FirstTab);
        var first = await Run(Settings());
        File.Delete(Path.Combine(first.ReportFolder, ReportWriter.ReportFileName));
        File.Delete(Path.Combine(first.ReportFolder, ReportWriter.LogFileName));
        string saved = SavedSongs().Single();
        File.SetLastWriteTimeUtc(saved, File.GetLastWriteTimeUtc(saved).AddHours(1));
        byte[] before = File.ReadAllBytes(saved);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"], new WatchSession());

        Assert.True(result.Files.Single().ReplacedFiles);
        Assert.NotEqual(before, File.ReadAllBytes(saved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WatchBatch_APartEditedDuringASession_StaysAndTheOtherPartsAreRenewed(bool nextSession)
    {
        var settings = WatchSettings();
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = 2;
        var session = new WatchSession();
        WriteSong("Scale.gp", FourBarTab);
        await Run(settings, ["Scale.gp"], session);
        string[] parts = SavedSongs();
        byte[] edited = Edit(parts[0]);
        byte[] second = File.ReadAllBytes(parts[1]);
        WriteSong("Riff.gp", OtherTab);
        await Run(settings, ["Riff.gp"], session);

        WriteSong("Scale.gp", FourBarTab.Replace("3.5 0.4", "7.6 10.6", StringComparison.Ordinal).Replace("0.3 2.3", "7.3 9.3", StringComparison.Ordinal));
        var result = await Run(settings, ["Scale.gp"], nextSession ? new WatchSession() : session);

        Assert.Equal(edited, File.ReadAllBytes(parts[0]));
        Assert.NotEqual(second, File.ReadAllBytes(parts[1]));
        Assert.Contains(result.Files.Single().Warnings, warning => warning.Contains(Path.GetFileName(parts[0]), StringComparison.Ordinal));
    }

    [Fact]
    public async Task WatchBatch_AfterGuitarProAndThenMidiUnderSkip_ReplacesBothKinds()
    {
        WriteSong("Scale.gp", FirstTab);
        await Run(Settings());
        var settings = Settings();
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        await Run(settings);
        string midi = Directory.GetFiles(output, "*.mid", SearchOption.AllDirectories).Single();
        byte[] midiBefore = File.ReadAllBytes(midi);
        byte[] guitarProBefore = File.ReadAllBytes(SavedSongs().Single());

        WriteSong("Scale.gp", ChangedTab);
        WatchBatch.Apply(settings);
        await Run(settings, ["Scale.gp"], new WatchSession());

        Assert.NotEqual(midiBefore, File.ReadAllBytes(midi));
        Assert.NotEqual(guitarProBefore, File.ReadAllBytes(SavedSongs().Single()));
    }

    [Fact]
    public async Task WatchBatch_NewSongThatIsAnExactCopyOfAnyFolderSong_IsSkipped_AndTheOriginalIsNotMarked()
    {
        WriteSong("Song.gp", FirstTab);
        WriteSong("Other.gp", OtherTab);
        File.Copy(Path.Combine(input, "Song.gp"), Path.Combine(input, "Song copy.gp"));
        var settings = WatchSettings();
        settings.Library.ExactCopies = CopyMode.Skip;

        var result = await Run(settings, ["Song copy.gp", "Other.gp"], new WatchSession());

        var copy = result.Files.Single(file => file.RelativePath == "Song copy.gp");
        Assert.Equal(FileStatus.Skipped, copy.Status);
        Assert.Equal("Song.gp", copy.ExactCopyOf);
        Assert.StartsWith(LibraryChecks.ExactCopyReasonStart, copy.Reason);
        Assert.Equal(FileStatus.Success, result.Files.Single(file => file.RelativePath == "Other.gp").Status);
    }

    [Fact]
    public async Task WatchBatch_NewSongWithTheSameMusicAsASongOfTheSession_IsSkippedWhenSkipSameMusicIsOn()
    {
        WriteSong("Riff.gp", OtherTab);
        var settings = Settings();
        settings.Library.SkipSameMusic = true;
        var firstRun = await Run(settings);
        var session = new WatchSession();
        session.Seed(firstRun.Files, input, output);
        WriteSong("Riff again.gp", OtherTab.Replace("Riff", "Riff again", StringComparison.Ordinal));
        var watchSettings = WatchSettings();
        watchSettings.Library.SkipSameMusic = true;

        var skipped = await Run(watchSettings, ["Riff again.gp"], session);
        var processed = await Run(watchSettings, ["Riff again.gp"], new WatchSession());

        Assert.Equal(FileStatus.Skipped, skipped.Files.Single().Status);
        Assert.StartsWith(LibraryChecks.SameMusicReasonStart, skipped.Files.Single().Reason);
        Assert.Equal("Riff.gp", skipped.Files.Single().SameMusicAs);
        Assert.Equal(FileStatus.Success, processed.Files.Single().Status);
    }

    [Fact]
    public async Task WatchBatch_SameMusicWithAlsoAcrossSongs_StillSaysWhereThatMusicIsSaved()
    {
        WriteSong("Riff.gp", OtherTab);
        var settings = Settings();
        settings.Library.SkipSameMusic = true;
        settings.Duplicates.AcrossSongs = true;
        var firstRun = await Run(settings);
        var session = new WatchSession();
        session.Seed(firstRun.Files, input, output);
        WriteSong("Riff again.gp", OtherTab.Replace("Riff", "Riff again", StringComparison.Ordinal));
        var watchSettings = WatchSettings();
        watchSettings.Library.SkipSameMusic = true;
        watchSettings.Duplicates.AcrossSongs = true;

        var result = await Run(watchSettings, ["Riff again.gp"], session);

        // With the riff library on, the sentence also names the part.
        Assert.StartsWith("Same music as Riff.gp", result.Files.Single().Reason, StringComparison.Ordinal);
        Assert.Contains(", saved as ", result.Files.Single().Reason, StringComparison.Ordinal);
        Assert.Contains(Path.GetFileName(SavedSongs().Single()), result.Files.Single().Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WatchBatch_OtherSongWithTheSameOutputName_NeverOverwritesTheFirstSongsFiles()
    {
        var settings = Settings();
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = TitleOnlyTemplate;
        WriteSong("Song.gp", FirstTab);
        var firstRun = await Run(settings);
        string savedPath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(savedPath);
        var session = new WatchSession();
        session.Seed(firstRun.Files, input, output);

        WriteSong("Other.gp", ChangedTab);
        var watchSettings = Settings();
        watchSettings.Output.FolderPerSong = false;
        watchSettings.Output.FileNameTemplate = TitleOnlyTemplate;
        WatchBatch.Apply(watchSettings);
        var result = await Run(watchSettings, ["Other.gp"], session);

        // The reports name the file for the first song, so its name is taken and the other song gets a number, also with Skip.
        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.False(result.Files.Single().ReplacedFiles);
        Assert.Equal(before, File.ReadAllBytes(savedPath));
        Assert.Equal(2, SavedSongs().Length);
    }

    [Fact]
    public async Task WatchBatch_AFileTheSessionRemembersForAnotherSong_IsNotThisSongsName()
    {
        var settings = Settings();
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = TitleOnlyTemplate;
        WriteSong("Song.gp", FirstTab);
        var session = new WatchSession();
        session.Seed((await Run(settings)).Files, input, output);
        string savedPath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(savedPath);
        // No report names the file any more; only the session knows that it is the first song's.
        Directory.Delete(Path.Combine(output, ReportWriter.ReportsFolderName), recursive: true);

        WriteSong("Other.gp", ChangedTab);
        WatchBatch.Apply(settings);
        var result = await Run(settings, ["Other.gp"], session);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.Equal(before, File.ReadAllBytes(savedPath));
        Assert.Equal(2, SavedSongs().Length);
    }

    [Fact]
    public async Task WatchBatch_TheSameRiffUnderANewName_LeavesTheFirstSongsFiles()
    {
        var settings = Settings();
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = "{title}";
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        settings.Library.SkipSameMusic = true;
        var session = new WatchSession();
        WriteSong("Riff.gp", OtherTab);
        await Run(settings, ["Riff.gp"], session);
        var before = SavedSongs().ToDictionary(path => path, File.ReadAllBytes);

        WriteSong("Riff (ver 2).gp", OtherTab);
        var result = await Run(settings, ["Riff (ver 2).gp"], session);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Skipped, song.Status);
        Assert.Contains(Path.GetFileName(before.Keys.Single()), song.Reason);
        Assert.Equal(before.Keys, SavedSongs());
        Assert.All(before, file => Assert.Equal(file.Value, File.ReadAllBytes(file.Key)));
    }

    [Fact]
    public async Task WatchBatch_OtherSongWithTheSameOutputName_WithAddNumberGetsANumber()
    {
        var settings = Settings();
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = TitleOnlyTemplate;
        settings.Output.IfFileExists = ExistingFileMode.AddNumber;
        WriteSong("Song.gp", FirstTab);
        var firstRun = await Run(settings);
        string savedPath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(savedPath);
        var session = new WatchSession();
        session.Seed(firstRun.Files, input, output);

        WriteSong("Other.gp", ChangedTab);
        WatchBatch.Apply(settings);
        var result = await Run(settings, ["Other.gp"], session);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.Equal(before, File.ReadAllBytes(savedPath));
        Assert.Equal(2, SavedSongs().Length);

        // Changed again: it writes over its own " (2)" file instead of adding " (3)".
        WriteSong("Other.gp", FourBarTab);
        var second = await Run(settings, ["Other.gp"], session);

        Assert.True(second.Files.Single().ReplacedFiles);
        Assert.Equal(before, File.ReadAllBytes(savedPath));
        Assert.Equal(2, SavedSongs().Length);
    }

    [Fact]
    public async Task WatchBatch_ChangedSongWithFewerParts_KeepsOldFilesAndSaysSo()
    {
        var settings = Settings();
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = 2;
        WriteSong("Scale.gp", FourBarTab);
        var session = new WatchSession();
        var first = await Run(settings, ["Scale.gp"], session);
        int partsBefore = SavedSongs().Length;
        Assert.True(partsBefore > 1);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(settings, ["Scale.gp"], session);

        // The new single part has a new name, so both old parts stay beside it: nothing is deleted.
        Assert.Equal(partsBefore + 1, SavedSongs().Length);
        Assert.Contains(result.Notices, notice => notice.StartsWith("Old files of Scale.gp kept: 2", StringComparison.Ordinal));
        Assert.Contains(result.Files.Single().Warnings, warning => warning.StartsWith("Old files kept: ", StringComparison.Ordinal));
        string log = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.LogFileName));
        Assert.Contains("Old files of Scale.gp kept: ", log);
        Assert.NotEqual("", first.ReportFolder);
    }

    [Fact]
    public async Task WatchBatch_NewSong_IsWrittenAndNotCalledReplaced()
    {
        WriteSong("Scale.gp", FirstTab);

        var result = await Run(WatchSettings(), null, new WatchSession());

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.False(result.Files.Single().ReplacedFiles);
    }

    [Fact]
    public async Task NormalRun_WithSkip_StillSkipsSongsWhoseFilesExist()
    {
        WriteSong("Scale.gp", FirstTab);
        await Run(Settings());
        string scalePath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(scalePath);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(Settings());

        Assert.Equal(FileStatus.Skipped, result.Files.Single().Status);
        Assert.False(result.Files.Single().ReplacedFiles);
        Assert.Equal(before, File.ReadAllBytes(scalePath));
    }

    [Fact]
    public void WatchBatch_ExactCopiesGoToSkipNotTheRecycleBin()
    {
        var settings = Settings();
        settings.Library.ExactCopies = CopyMode.RecycleBin;

        WatchBatch.Apply(settings);

        Assert.Equal(CopyMode.Skip, settings.Library.ExactCopies);
    }

    [Fact]
    public async Task WatchSession_TwoBatches_MakeOneReportFolderWithEverySong()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        var first = await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Riff.gp", OtherTab);
        var second = await Run(WatchSettings(), ["Riff.gp"], session);
        // report.csv is written at most every half minute, and when watching stops.
        session.End();

        Assert.NotEqual("", first.ReportFolder);
        Assert.Equal(first.ReportFolder, second.ReportFolder);
        Assert.Single(Directory.GetDirectories(Path.Combine(output, ReportWriter.ReportsFolderName)));
        string csv = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("Scale.gp", csv);
        Assert.Contains("Riff.gp", csv);
        string log = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.LogFileName));
        Assert.Equal(2, log.Split("Process started").Length - 1);
    }

    [Fact]
    public async Task WatchSession_DeletedReportFolder_IsMadeAgainWithItsLists()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        var first = await Run(WatchSettings(), ["Scale.gp"], session);
        Directory.Delete(first.ReportFolder, recursive: true);
        WriteSong("Riff.gp", OtherTab);

        var second = await Run(WatchSettings(), ["Riff.gp"], session);

        Assert.NotEqual("", second.ReportFolder);
        string csv = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("Scale.gp", csv);
        Assert.Contains("Riff.gp", csv);
        string written = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.WrittenFilesName));
        Assert.Contains("Scale.gp", written);
    }

    [Fact]
    public async Task WatchSession_ChangedSong_HasOneRowInTheReport()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Scale.gp", ChangedTab);
        var second = await Run(WatchSettings(), ["Scale.gp"], session);

        string csv = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.ReportFileName));
        Assert.Equal(1, csv.Split("Scale.gp").Length - 1);
        Assert.Single(session.Files);
    }

    [Fact]
    public async Task WatchSession_SongChangedTwice_HasOneRowAndTheLogHasTheReplacedLines()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Scale.gp", ChangedTab);
        await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Scale.gp", OtherTab);
        var third = await Run(WatchSettings(), ["Scale.gp"], session);

        string csv = File.ReadAllText(Path.Combine(third.ReportFolder, ReportWriter.ReportFileName));
        Assert.Equal(1, csv.Split("Scale.gp").Length - 1);
        Assert.Single(session.Files);
        string log = File.ReadAllText(Path.Combine(third.ReportFolder, ReportWriter.LogFileName));
        Assert.Equal(2, log.Split("Replaced the files of Scale.gp").Length - 1);
        Assert.Equal(1, third.Successful);
    }

    [Fact]
    public async Task Preview_ThenWatchFolder_DoesNotSkipANewSongAsSameMusic()
    {
        WriteSong("Riff.gp", OtherTab);
        var settings = WatchSettings();
        settings.Library.SkipSameMusic = true;
        var preview = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        var session = new WatchSession();
        session.Seed(preview.Files, input, output);
        WriteSong("Riff again.gp", OtherTab.Replace("Riff", "Riff again", StringComparison.Ordinal));

        var result = await Run(settings, ["Riff again.gp"], session);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
    }

    /// <summary>A second songs folder with its own song of the given name, watched into the same save folder.</summary>
    private WizardSettings WatchOtherFolder(string name, string alphaTex)
    {
        string other = Path.Combine(temp.Path, "other");
        Directory.CreateDirectory(other);
        File.WriteAllBytes(Path.Combine(other, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
        var settings = WatchSettings();
        settings.Input.InputFolder = other;
        return settings;
    }

    [Fact]
    public async Task WatchBatch_SongOfAnotherSongsFolder_NeverWritesOverTheFilesOfTheFolderBefore()
    {
        WriteSong("Scale.gp", FirstTab);
        var firstRun = await Run(Settings());
        string savedPath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(savedPath);
        var watchSettings = WatchOtherFolder("Scale.gp", ChangedTab);
        var session = new WatchSession();
        session.Seed(firstRun.Files, watchSettings.Input.InputFolder, output);

        var result = await Run(watchSettings, ["Scale.gp"], session);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Skipped, song.Status);
        Assert.False(song.ReplacedFiles);
        Assert.Contains(song.Parts, part => part.Reason == PartWriter.ExistsReason);
        Assert.Equal(before, File.ReadAllBytes(savedPath));
        Assert.Single(SavedSongs());
    }

    [Fact]
    public async Task WatchBatch_SameMusicAsASongOfAnotherSongsFolder_IsProcessed()
    {
        WriteSong("Riff.gp", OtherTab);
        var firstRun = await Run(Settings());
        var watchSettings = WatchOtherFolder("Riff again.gp", OtherTab.Replace("Riff", "Riff again", StringComparison.Ordinal));
        watchSettings.Library.SkipSameMusic = true;
        var session = new WatchSession();
        session.Seed(firstRun.Files, watchSettings.Input.InputFolder, output);

        var result = await Run(watchSettings, ["Riff again.gp"], session);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
    }

    [Fact]
    public async Task WatchSession_RunIntoAnotherSaveFolder_GivesNoOwnFilesAndNoOriginals()
    {
        WriteSong("Scale.gp", FirstTab);
        var firstRun = await Run(Settings());
        var session = new WatchSession();

        session.Seed(firstRun.Files, input, Path.Combine(temp.Path, "out2"));

        Assert.Null(session.OwnedBy("Scale.gp"));
        Assert.Empty(session.SongsForComparison);
    }

    [Fact]
    public async Task WatchSession_FoldersInOtherLetterCaseOrWithAClosingBackslash_AreTheSameFolders()
    {
        WriteSong("Scale.gp", FirstTab);
        var firstRun = await Run(Settings());
        var session = new WatchSession();

        session.Seed(firstRun.Files, input.ToUpperInvariant() + "\\", output.ToUpperInvariant() + "\\");

        Assert.NotNull(session.OwnedBy("Scale.gp"));
        Assert.Single(session.SongsForComparison);
    }

    [Fact]
    public async Task WatchSession_AfterTheOriginalWasRenamed_TheNextTwinIsStillSkipped()
    {
        var settings = WatchSettings();
        settings.Library.SkipSameMusic = true;
        var session = new WatchSession();
        WriteSong("Fade.gp", OtherTab);
        await Run(settings, ["Fade.gp"], session);
        File.Move(Path.Combine(input, "Fade.gp"), Path.Combine(input, "Metallica - Fade.gp"));
        await Run(settings, ["Metallica - Fade.gp"], session);
        WriteSong("Zeta.gp", OtherTab.Replace("Riff", "Zeta", StringComparison.Ordinal));

        var result = await Run(settings, ["Zeta.gp"], session);

        Assert.Equal(FileStatus.Skipped, result.Files.Single().Status);
        Assert.Equal("Metallica - Fade.gp", result.Files.Single().SameMusicAs);
    }
}
