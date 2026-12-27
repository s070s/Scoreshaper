using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Batch;

public sealed class BatchProcessorTests : IDisposable
{
    private readonly TempFolder temp = new("batch");
    private readonly string input;
    private readonly string output;

    public BatchProcessorTests()
    {
        input = Path.Combine(root, "in");
        output = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(input, "sub"));
        var frets = Enumerable.Range(0, 24).Select(bar => bar % 6).ToArray();
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        File.WriteAllBytes(Path.Combine(input, "sub", "other.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8)));
        File.WriteAllText(Path.Combine(input, "broken.gp5"), "not a guitar pro file");
        File.WriteAllText(Path.Combine(input, "~$temp.gp"), "office temp");
    }

    public void Dispose() => temp.Dispose();

    private string root => temp.Path;

    private WizardSettings SettingsFor(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    /// <summary>Adds songs with different music (so none is a copy of another) named prefix00.gp, prefix01.gp, ...</summary>
    private void AddGoodSongs(string prefix, int count)
    {
        for (int index = 0; index < count; index++)
        {
            var frets = new[] { index, 1, 2, 3, 4, 5, 6, 7 };
            File.WriteAllBytes(Path.Combine(input, $"{prefix}{index:00}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        }
    }

    /// <summary>A Process run watched by a size guard that asks above <paramref name="limit"/> files and goes on.</summary>
    private static async Task<(int FilesWritten, int Questions)> RunGuardedAsync(WizardSettings settings, int limit)
    {
        int questions = 0;
        var guard = new RunSizeGuard(limit, _ => { questions++; return true; }, () => { });
        using (guard.Use())
        {
            await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        }

        return (guard.FilesWritten, questions);
    }

    [Fact]
    public async Task SizeGuard_CountsOnlyTheFilesThatWillBeWritten()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        var first = await RunGuardedAsync(settings, 1000);

        var second = await RunGuardedAsync(settings, 1);
        int songFilesBefore = SongFileCount();
        AddGoodSongs("new", 1);
        var withOneNewSong = await RunGuardedAsync(settings, 1000);
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        var overwrite = await RunGuardedAsync(settings, 1000);

        Assert.Equal((0, 0), second);
        int newSongFiles = SongFileCount() - songFilesBefore;
        Assert.Equal(newSongFiles, withOneNewSong.FilesWritten);
        Assert.Equal(first.FilesWritten + withOneNewSong.FilesWritten, overwrite.FilesWritten);
    }

    private int SongFileCount() =>
        Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories)
            .Count(path => Path.GetExtension(path) is ".gp" or ".mid");

    [Theory]
    [InlineData(RetuneTarget.DropD, "song - Drop D.gp")]
    [InlineData(RetuneTarget.Off, "song - Standard.gp")]
    public async Task TheTuningInAFileName_IsTheTuningTheFileHas(RetuneTarget retune, string expectedName)
    {
        var settings = SettingsFor(BuiltInPresets.ConvertOnlyPresetName);
        settings.Output.Format = OutputFormat.GuitarPro;
        settings.Output.FileNameTemplate = "{song} - {tuning}";
        settings.Pitch.Retune = retune;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.Equal(expectedName, Path.GetFileName(song.Parts.Single().Outputs.Single()));
    }

    [Fact]
    public void Scanner_SkipsTempFilesAndOutputFolder()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Output.OutputFolder = Path.Combine(input, "out");
        Directory.CreateDirectory(settings.Output.OutputFolder);
        File.WriteAllText(Path.Combine(settings.Output.OutputFolder, "x.gp"), "x");

        var files = SourceScanner.Scan(settings.Input, settings.Output.OutputFolder);

        Assert.Equal(3, files.Count);
        Assert.DoesNotContain(files, file => file.Contains("~$"));
    }

    [Fact]
    public void Validator_RejectsInputFolderInsideOutputFolder()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Output.OutputFolder = root;

        var problems = SettingsValidator.Validate(settings);

        Assert.Contains(problems, problem => problem.Field == "Output.OutputFolder");
        Assert.Empty(SettingsValidator.Validate(SettingsFor("Every 8 bars")));
    }

    [Fact]
    public async Task Process_ShowsAWholeSongRemovalThatFallsBetweenParts()
    {
        // A A B, four bars each: the second A is removed before splitting into 4-bar parts, so it lies between the parts.
        string songFolder = Path.Combine(root, "removal");
        Directory.CreateDirectory(songFolder);
        File.WriteAllBytes(Path.Combine(songFolder, "riff.gp"),
            TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 0, 2, 3, 5, 7, 8, 10, 12)));
        var settings = SettingsFor("Every 4 bars");
        settings.Input.InputFolder = songFolder;
        settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        var parts = result.Files.Single().Parts;
        Assert.Equal(["1-4", "9-12"], parts.Select(part => part.OriginalBars));
        Assert.Equal("", parts[0].RemovedDuplicates);
        Assert.StartsWith("bars 5-8 left out", parts[1].RemovedDuplicates);
        Assert.Equal("", parts[0].LeftOutSummary);
        Assert.Equal("4 bars left out: 1 repeat of bars 1-4", parts[1].LeftOutSummary);
    }

    [Theory]
    [InlineData(OperationTiming.BeforeSplit)]
    [InlineData(OperationTiming.AfterSplit)]
    public async Task TrackOperations_UseSongTrackNumbersAndReportTheResult(OperationTiming when)
    {
        // Tracks G, L, R; only #2 and #3 are kept, then "#2" (L) is removed.
        string songFolder = Path.Combine(root, "tracks");
        Directory.CreateDirectory(songFolder);
        var song = Tracks.TrackSongs.Build("\\track \"G\" :1 0.6 |", "\\track \"L\" :1 2.6 |", "\\track \"R\" :1 3.6 |");
        File.WriteAllBytes(Path.Combine(songFolder, "three.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songFolder;
        settings.Tracks.KeepTracks = "#2, #3";
        settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "#2", When = when });

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        Assert.Equal("R", part.Tracks);
    }

    // Rhythm plays bars 1-4 again as bars 5-8; no other track repeats anything.
    private static readonly string[] RiffBand =
    [
        "\\track \"Drums\" :2 12.6 12.6 | 13.6 13.6 | 14.6 14.6 | 15.6 15.6 | 16.6 16.6 | 17.6 17.6 | 18.6 18.6 | 19.6 19.6 |",
        "\\track \"Rhythm\" :2 0.6 0.6 | 2.6 2.6 | 3.6 3.6 | 5.6 5.6 | 0.6 0.6 | 2.6 2.6 | 3.6 3.6 | 5.6 5.6 |",
        "\\track \"Lead\" :2 1.6 2.6 | 3.6 4.6 | 6.6 7.6 | 8.6 9.6 | 10.6 11.6 | 12.6 13.6 | 14.6 15.6 | 16.6 17.6 |",
        "\\track \"Bass\" :2 0.5 1.5 | 2.5 3.5 | 4.5 5.5 | 6.5 7.5 | 8.5 9.5 | 10.5 11.5 | 12.5 13.5 | 14.5 15.5 |",
    ];

    private async Task<FileReport> RunRiffBand(string theseTracks, TrackOperationSettings? change, Action<WizardSettings>? more = null)
    {
        string songFolder = Path.Combine(root, "band");
        Directory.CreateDirectory(songFolder);
        File.WriteAllBytes(Path.Combine(songFolder, "band.gp"), TestSongs.ToGuitarProBytes(Tracks.TrackSongs.Build(RiffBand)));
        var settings = SettingsFor("Every 4 bars");
        settings.Input.InputFolder = songFolder;
        settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        settings.Tracks.AnalysisMode = AnalysisTracksMode.TrackRule;
        settings.Tracks.AnalysisRule = theseTracks;
        if (change != null)
        {
            settings.Tracks.Operations.Add(change);
        }

        more?.Invoke(settings);
        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        return result.Files.Single();
    }

    [Theory]
    [InlineData("#2", TrackOperationKind.Remove, "#1")]
    [InlineData("\"Rhythm\"", TrackOperationKind.Rename, "All")]
    public async Task TheseTracks_NamesTheTracksAsLoaded(string theseTracks, TrackOperationKind kind, string rule)
    {
        var change = new TrackOperationSettings
        {
            Kind = kind,
            Rule = rule,
            ReplaceText = "Rhythm",
            WithText = "Guitar 1",
            When = OperationTiming.BeforeSplit,
        };

        var song = await RunRiffBand(theseTracks, change);

        Assert.Equal(["1-4"], song.Parts.Select(part => part.OriginalBars));
    }

    [Fact]
    public async Task TheseTracks_AreAlsoTheSameForEveryCopyOfEveryNBeats()
    {
        var change = new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "#1", When = OperationTiming.BeforeSplit };

        var song = await RunRiffBand("#2", change, settings =>
        {
            settings.Split.Method = SplitMethod.EveryNBeats;
            settings.Split.BeatsPerPart = 2;
            settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        });

        var partsPerTrack = song.Parts.GroupBy(part => part.Group).Select(group => group.Count()).ToList();
        Assert.Equal(3, partsPerTrack.Count);
        // Lead, the second track once the drums are gone, never repeats: searched in it, all 16 pieces would stay.
        Assert.All(partsPerTrack, count => Assert.InRange(count, 1, 8));
        Assert.All(partsPerTrack, count => Assert.Equal(partsPerTrack[0], count));
    }

    [Fact]
    public async Task TheseTracks_ThatNoTrackMatches_AreNamedInANote()
    {
        var song = await RunRiffBand("\"Nobody\"", null);

        Assert.Contains("No track matches \"These tracks\", so repeats were looked for in the saved tracks.", song.Warnings);
    }

    [Theory]
    [InlineData("", "notitle - 01")]
    [InlineData("\\title \"Named\" ", "Named - 01")]
    public async Task ASongWithoutATitle_IsNamedByItsFileNameWhereTheTitleIsAsked(string title, string expectedName)
    {
        string songFolder = Path.Combine(root, "titles");
        Directory.CreateDirectory(songFolder);
        var score = TestSongs.FromAlphaTex(title + "\\tempo 120 . :1 0.6 | 2.6 |");
        File.WriteAllBytes(Path.Combine(songFolder, "notitle.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = SettingsFor("Every 4 bars");
        settings.Input.InputFolder = songFolder;
        settings.Output.FileNameTemplate = "{title} - {part:00}";

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(expectedName, Path.GetFileNameWithoutExtension(part.Outputs[0]));
    }

    [Fact]
    public async Task KeepTracks_NamesTheTracksAsLoaded_SoARenameBeforeTheSplitNeverDropsAKeptTrack()
    {
        string songFolder = Path.Combine(root, "renamed");
        Directory.CreateDirectory(songFolder);
        var song = Tracks.TrackSongs.Build("\\track \"Lead Guitar\" :1 0.6 |", "\\track \"Bass\" :1 3.6 |");
        File.WriteAllBytes(Path.Combine(songFolder, "two.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songFolder;
        settings.Tracks.KeepTracks = "\"Lead Guitar\"";
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.Rename,
            Rule = "All",
            ReplaceText = "Lead",
            WithText = "Solo",
            When = OperationTiming.BeforeSplit,
        });

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        Assert.Equal("Solo Guitar", part.Tracks);
    }

    [Fact]
    public async Task KeepTracks_ACopyOfAKeptTrackStaysKept_ButANewlyNamedOtherTrackIsNot()
    {
        string songFolder = Path.Combine(root, "copied");
        Directory.CreateDirectory(songFolder);
        var song = Tracks.TrackSongs.Build("\\track \"Lead\" :1 0.6 |", "\\track \"Bass\" :1 3.6 |");
        File.WriteAllBytes(Path.Combine(songFolder, "two.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songFolder;
        settings.Tracks.KeepTracks = "\"Lead\"";
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.Duplicate,
            Rule = "\"Lead\"",
            Copies = 1,
            When = OperationTiming.BeforeSplit,
        });
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.Rename,
            Rule = "\"Bass\"",
            ReplaceText = "Bass",
            WithText = "Lead Bass",
            When = OperationTiming.BeforeSplit,
        });

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        Assert.Equal("Lead, Lead (copy)", part.Tracks);
    }

    [Theory]
    [InlineData("\"Drums\", \"Electric Bass (finger)\"", "Guitar,Bass,Drums",
        "Keep tracks: no track here is called \"Electric Bass (finger)\". Saved: Drums. Left out: Guitar, Bass.")]
    [InlineData("\"Drums\", \"Flute\", \"Oboe\"", "Bass,Drums", "Keep tracks: no track here is called \"Flute\" or \"Oboe\". Saved: Drums. Left out: Bass.")]
    [InlineData("\"Drums\", \"Bass\", \"Flute\"", "Bass,Drums", "")]
    [InlineData("\"Drums\", \"Bass\"", "Guitar,Bass,Drums", "")]
    [InlineData("Guitars, Bass", "Guitar,Drums", "")]
    public async Task KeepTracks_ANameThatFindsNoTrack_GetsANoteWhenTracksAreLeftOut(string rule, string trackNames, string note)
    {
        var report = await RunKeepTracks(rule, trackNames);

        Assert.Equal(FileStatus.Success, report.Parts.Single().Status);
        Assert.Equal(note, string.Join(" ", report.Warnings.Where(warning => warning.StartsWith("Keep tracks:", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task KeepTracks_NoNameFindsATrack_SkipsTheSongWithTheReason()
    {
        var report = await RunKeepTracks("\"Flute\"", "Bass,Drums");

        Assert.Equal(FileStatus.Skipped, report.Status);
        Assert.Equal("No track matches the \"Keep tracks\" rule, so there is nothing to save.", report.Reason);
        Assert.DoesNotContain(report.Warnings, warning => warning.StartsWith("Keep tracks:", StringComparison.Ordinal));
    }

    /// <summary>Runs one song with these tracks (names with commas between them) under the Keep tracks rule.</summary>
    private async Task<FileReport> RunKeepTracks(string rule, string trackNames)
    {
        string songFolder = Path.Combine(root, "kept");
        Directory.CreateDirectory(songFolder);
        var parts = trackNames.Split(',').Select(name => name == "Drums"
            ? $"\\track \"{name}\" \\instrument percussion :1 36 |"
            : $"\\track \"{name}\" \\instrument {(name == "Bass" ? 33 : 25)} :1 0.4 |");
        var song = Tracks.TrackSongs.Build([.. parts]);
        File.WriteAllBytes(Path.Combine(songFolder, "song.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songFolder;
        settings.Tracks.KeepTracks = rule;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        return result.Files.Single();
    }

    [Fact]
    public async Task AfterSplitOperationThatLeavesNoTracks_SkipsLikeBeforeSplit()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.KeepOnly,
            Rule = "Drums",
            When = OperationTiming.AfterSplit,
        });

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.Equal(FileStatus.Skipped, song.Status);
        Assert.Contains("Nothing to save", song.Reason);
    }

    [Fact]
    public async Task Preview_ShowsTheNamesProcessWillUse()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Output.FileNameTemplate = "{song}";
        settings.Output.Format = OutputFormat.GuitarPro;

        var preview = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        var written = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var previewNames = preview.Files.Single(file => file.RelativePath == "song.gp").Parts.SelectMany(part => part.Outputs);
        var writtenNames = written.Files.Single(file => file.RelativePath == "song.gp").Parts.SelectMany(part => part.Outputs);
        Assert.Equal(writtenNames.Select(Path.GetFileName), previewNames.Select(Path.GetFileName));
        Assert.Contains("song (2).gp", previewNames.Select(Path.GetFileName));
    }

    [Fact]
    public async Task Process_WithASongLimit_SavesTheFirstSongsByNameAndSkipsTheRest()
    {
        var settings = SettingsFor("Every 8 bars");

        var result = await new BatchProcessor(songLimit: 1).RunAsync(settings, false, null, CancellationToken.None);

        var leftOut = result.Files.Single(file => file.RelativePath == Path.Combine("sub", "other.gp"));
        Assert.Equal(FileStatus.Skipped, leftOut.Status);
        Assert.StartsWith("Over the Demo limit", leftOut.Reason);
        Assert.Empty(leftOut.Parts);
        Assert.Equal(FileStatus.Failed, result.Files.Single(file => file.RelativePath == "broken.gp5").Status);
        Assert.Equal(FileStatus.Success, result.Files.Single(file => file.RelativePath == "song.gp").Status);
        Assert.Contains(result.Notices, notice => notice.StartsWith("Demo version: 1 new song saved", StringComparison.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(output, "sub")));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task Process_WithASongLimit_ATwinUsesAPlaceOnlyWhenItIsSaved(bool skipsSameMusic, bool savesTheTwin)
    {
        string songs = Path.Combine(root, "twelve-with-twins");
        Directory.CreateDirectory(songs);
        for (int index = 0; index < 11; index++)
        {
            var score = TestSongs.FromBarFrets(index, 1, 2, 3, 4, 5, 6, 7);
            // The biggest file starts first, so the original is made the bigger one of the pair.
            score.Title = index == 0 ? "The original, which has a much longer title than its twin" : "";
            File.WriteAllBytes(Path.Combine(songs, $"g{index:00}.gp"), TestSongs.ToGuitarProBytes(score));
        }

        // The same music as g00 in another file, next by name.
        var twin = TestSongs.FromBarFrets(0, 1, 2, 3, 4, 5, 6, 7);
        File.WriteAllBytes(Path.Combine(songs, "g00x.gp"), TestSongs.ToGuitarProBytes(twin));
        var settings = SettingsFor("Every 8 bars");
        settings.Input.InputFolder = songs;
        settings.Library.SkipSameMusic = skipsSameMusic;
        // One song at a time: a twin that starts before its original is written first and has then used a place.
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor(songLimit: 10).RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(10, result.Successful);
        Assert.Equal(FileStatus.Success, result.Files.Single(file => file.RelativePath == "g00.gp").Status);
        Assert.Equal(savesTheTwin, result.Files.Single(file => file.RelativePath == "g00x.gp").Status == FileStatus.Success);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ASongLimit_ALargerTwinThatIsTakenOutUsesNoPlace(bool severalAtATime, bool previewOnly)
    {
        string songs = Path.Combine(root, "larger-twin");
        Directory.CreateDirectory(songs);
        for (int index = 0; index < 11; index++)
        {
            var score = TestSongs.FromBarFrets(index, 1, 2, 3, 4, 5, 6, 7);
            // The biggest files start first. g08 gets no title, so it starts last of the round, also with several songs at a time.
            score.Title = index == 8 ? "" : Words(index * 100, 20);
            File.WriteAllBytes(Path.Combine(songs, $"g{index:00}.gp"), TestSongs.ToGuitarProBytes(score));
        }

        // The same music as g08 under the longest title: the twin starts first and is written before its original.
        var twin = TestSongs.FromBarFrets(8, 1, 2, 3, 4, 5, 6, 7);
        twin.Title = Words(5000, 80);
        File.WriteAllBytes(Path.Combine(songs, "g08x.gp"), TestSongs.ToGuitarProBytes(twin));
        var settings = SettingsFor("Every 8 bars");
        settings.Input.InputFolder = songs;
        settings.Library.SkipSameMusic = true;
        settings.Run.ParallelFiles = severalAtATime;

        var result = await new BatchProcessor(songLimit: 10).RunAsync(settings, previewOnly, null, CancellationToken.None);

        Assert.Equal(10, result.Successful);
        Assert.Equal("g08.gp", result.Files.Single(file => file.RelativePath == "g08x.gp").SameMusicAs);
        Assert.StartsWith("Over the Demo limit", result.Files.Single(file => file.RelativePath == "g10.gp").Reason, StringComparison.Ordinal);
    }

    private static string Words(int first, int count) => string.Join(' ', Enumerable.Range(first, count).Select(number => $"word{number}"));

    [Fact]
    public async Task ASongLimit_ATwinOfAnEarlierWatchBatchUsesNoPlace()
    {
        string songs = Path.Combine(root, "watched-twin");
        Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 1, 2, 3, 4, 5, 6, 7)));
        var settings = SettingsFor("Every 8 bars");
        settings.Input.InputFolder = songs;
        settings.Library.SkipSameMusic = true;
        var session = new WatchSession();
        var processor = new BatchProcessor(songLimit: 2);
        await processor.RunAsync(settings, false, null, CancellationToken.None, ["a.gp"], session);
        var twin = TestSongs.FromBarFrets(0, 1, 2, 3, 4, 5, 6, 7);
        twin.Title = "The same music again";
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(twin));
        File.WriteAllBytes(Path.Combine(songs, "c.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(1, 1, 2, 3, 4, 5, 6, 7)));
        File.WriteAllBytes(Path.Combine(songs, "d.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(2, 1, 2, 3, 4, 5, 6, 7)));

        var result = await processor.RunAsync(settings, false, null, CancellationToken.None, ["b.gp", "c.gp", "d.gp"], session);

        Assert.Equal(2, result.Successful);
    }

    [Fact]
    public async Task Process_WithASongLimit_DamagedFilesDoNotUseItUp()
    {
        AddGoodSongs("g", 12);
        for (int index = 0; index < 8; index++)
        {
            File.WriteAllText(Path.Combine(input, $"a-damaged-{index}.gp5"), "not a guitar pro file");
        }

        var result = await new BatchProcessor(songLimit: 10).RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        // 14 good songs: 10 are saved although 9 damaged files come first by name.
        Assert.Equal(10, result.Successful);
        Assert.Equal(9, result.Failed);
        Assert.Equal(4, result.Files.Count(file => file.Reason.StartsWith("Over the Demo limit", StringComparison.Ordinal)));
        string note = Assert.Single(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Contains("10 new songs saved; 9 could not be made; 4 not tried because of the Demo limit", note);
    }

    [Fact]
    public async Task Process_WithASongLimit_SongsLeftOutByAFilterDoNotUseItUp()
    {
        File.WriteAllBytes(Path.Combine(input, "a-slow.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"Slow\" \\tempo 60 . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |")));
        File.WriteAllBytes(Path.Combine(input, "b-fast.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"Fast\" \\tempo 160 . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |")));
        var settings = SettingsFor("Every 8 bars");
        settings.Library.MinimumTempo = 100;

        var result = await new BatchProcessor(songLimit: 1).RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(FileStatus.Skipped, result.Files.Single(file => file.RelativePath == "a-slow.gp").Status);
        Assert.Equal(FileStatus.Success, result.Files.Single(file => file.RelativePath == "b-fast.gp").Status);
        Assert.Equal(1, result.Successful);
    }

    [Fact]
    public async Task Process_WithASongLimit_SecondRunOnTheSameFolderSaysNothingNewWasSaved()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor(songLimit: 1).RunAsync(settings, false, null, CancellationToken.None);

        var second = await new BatchProcessor(songLimit: 1).RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(0, second.Successful);
        string note = Assert.Single(second.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Contains("0 new songs saved", note);
        Assert.Contains("move the finished songs out of the songs folder, then press Process again", note);
        Assert.False(Directory.Exists(Path.Combine(output, "sub")));
    }

    [Fact]
    public async Task Process_WithASongLimit_CountsOnlySongsSaved()
    {
        File.Delete(Path.Combine(input, "broken.gp5"));
        AddGoodSongs("g", 17);
        for (int index = 0; index < 3; index++)
        {
            File.Copy(Path.Combine(input, "g00.gp"), Path.Combine(input, $"h{index}.gp"));
        }

        var settings = SettingsFor("Every 8 bars");
        settings.Library.ExactCopies = CopyMode.Skip;

        var result = await new BatchProcessor(songLimit: 10).RunAsync(settings, false, null, CancellationToken.None);

        // 22 songs, 3 of them exact copies: 19 are left, 10 are saved, 9 are not tried.
        Assert.Equal(22, result.Files.Count);
        Assert.Equal(10, result.Successful);
        string note = Assert.Single(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Contains("10 new songs saved", note);
        Assert.Contains("9 not tried because of the Demo limit", note);
    }

    [Fact]
    public async Task Preview_WithASongLimit_MarksTheSongsPastItAndSaysSo()
    {
        AddGoodSongs("g", 10);
        File.Delete(Path.Combine(input, "broken.gp5"));

        var result = await new BatchProcessor(songLimit: 10).RunAsync(SettingsFor("Every 8 bars"), true, null, CancellationToken.None);
        var unlimited = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), true, null, CancellationToken.None);

        Assert.Equal(12, result.Files.Count);
        Assert.Equal(FileStatus.Success, result.Files.Single(file => file.RelativePath == "g00.gp").Status);
        string[] pastSongs = ["song.gp", Path.Combine("sub", "other.gp")];
        foreach (string pastTheLimit in pastSongs)
        {
            var file = result.Files.Single(file => file.RelativePath == pastTheLimit);
            var planned = unlimited.Files.Single(file => file.RelativePath == pastTheLimit);
            Assert.Equal(FileStatus.Skipped, file.Status);
            Assert.StartsWith("Over the Demo limit", file.Reason);
            Assert.Equal(planned.Parts.Select(part => (part.OriginalBars, part.Section)), file.Parts.Select(part => (part.OriginalBars, part.Section)));
            Assert.All(file.Parts, part => Assert.Equal((FileStatus.Skipped, file.Reason, 0), (part.Status, part.Reason, part.Outputs.Count)));
            Assert.Equal("", file.SongSheet);
        }

        var past = new BatchResult { Files = [.. result.Files.Where(file => pastSongs.Contains(file.RelativePath))] };
        Assert.Equal(0, RunSizeNotices.CountFilesToWrite(past));
        Assert.Contains(result.Notices, notice => notice.Contains("Process saves 10 songs per run. Preview shows all", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_WithASongLimit_CountsOnlyTenOfElevenSongsThatExist()
    {
        AddGoodSongs("g", 9);
        File.Delete(Path.Combine(input, "broken.gp5"));
        await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        var preview = await new BatchProcessor(songLimit: 10).RunAsync(SettingsFor("Every 8 bars"), true, null, CancellationToken.None);

        Assert.Contains(preview.Notices, notice => notice.StartsWith("10 songs were skipped because their files already exist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_WithASongLimit_TheFileCountNamesAllTenReadySongs()
    {
        // The first songs by name are too slow for the tempo filter, so they use no place of the limit.
        for (int index = 0; index < 3; index++)
        {
            var slow = TestSongs.FromAlphaTex($"\\title \"Slow\" \\tempo 60 . :4 {index}.6 {index}.6 {index}.6 {index}.6 |");
            File.WriteAllBytes(Path.Combine(input, $"a{index:00}.gp"), TestSongs.ToGuitarProBytes(slow));
        }

        AddGoodSongs("g", 10);
        File.Delete(Path.Combine(input, "broken.gp5"));
        var settings = SettingsFor("Every 8 bars");
        settings.Library.MinimumTempo = 100;

        var preview = await new BatchProcessor(songLimit: 10).RunAsync(settings, true, null, CancellationToken.None);

        Assert.Contains("(10 songs,", RunSizeNotices.FileCountLine(preview, 10));
    }

    [Fact]
    public async Task RunAgainAndReplace_MakesOnlyTheSongsWhoseFilesWereThere()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        string otherFolder = Path.Combine(output, "sub");
        Directory.Delete(otherFolder, recursive: true);
        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        // The second run made these files again, so they are not among the ones that were there.
        var justMade = Directory.GetFiles(otherFolder, "*", SearchOption.AllDirectories)
            .ToDictionary(path => path, path => (Bytes: File.ReadAllBytes(path), Time: File.GetLastWriteTimeUtc(path)));

        var songs = ExistingFilesSkips.Songs(second.Files);
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        var third = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, [.. songs.Select(file => file.RelativePath)]);

        Assert.Equal(["song.gp"], third.Files.Select(file => file.RelativePath));
        Assert.NotEmpty(justMade);
        Assert.All(justMade, file =>
        {
            Assert.Equal(file.Value.Bytes, File.ReadAllBytes(file.Key));
            Assert.Equal(file.Value.Time, File.GetLastWriteTimeUtc(file.Key));
        });
        Assert.Contains(second.Notices, notice => notice.StartsWith("1 song was skipped because their files already exist", StringComparison.Ordinal));
        Assert.StartsWith("Make the files of 1 song again?", ExistingFilesSkips.Question(songs.Count));
    }

    [Fact]
    public async Task Preview_BelowTheSongLimit_PlansEverySong()
    {
        var settings = SettingsFor("Every 8 bars");

        var result = await new BatchProcessor(songLimit: 10).RunAsync(settings, true, null, CancellationToken.None);

        Assert.DoesNotContain(result.Files, file => file.Reason.StartsWith("Over the Demo limit", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Process_WithoutASongLimit_SavesEverySong()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.False(Core.Settings.ProductInfo.IsDemo);
        Assert.DoesNotContain(result.Files, file => file.Reason.StartsWith("Over the Demo limit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Process_SongsWithTheSameNameGetTheirOwnFolders()
    {
        File.Copy(Path.Combine(input, "song.gp"), Path.Combine(input, "song.gp5"));
        File.Delete(Path.Combine(input, "broken.gp5"));

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.Equal(3, result.Successful);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(output, "song (gp)"), "*.gp").Length);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(output, "song (gp5)"), "*.gp").Length);
        Assert.False(Directory.Exists(Path.Combine(output, "song")));
    }

    [Fact]
    public async Task Process_BadFileDoesNotStopBatch_AndWritesReport()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Equal(2, result.Successful);
        var broken = result.Files.Single(file => file.RelativePath == "broken.gp5");
        Assert.StartsWith("This is not a Guitar Pro, MIDI or MusicXML file", broken.Reason);
        string csv = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("song.gp", csv);
        Assert.Contains("\"bars 1-8\"", csv);
        Assert.True(File.Exists(Path.Combine(result.ReportFolder, ReportWriter.LogFileName)));
        Assert.True(File.Exists(Path.Combine(output, "song", "song - 01 - Section A.gp")) ||
            Directory.GetFiles(Path.Combine(output, "song"), "*.gp").Length == 3);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(output, "song"), "*.mid").Length);
    }

    [Fact]
    public async Task Process_SkipsExistingFilesOnSecondRun()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(2, second.Skipped);
        Assert.Contains(second.Notices, notice => notice.StartsWith("2 songs were skipped because their files already exist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Process_SecondRun_ExistingFilesNoticeOffersRunAgainAndReplace()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        string existing = Assert.Single(second.Notices, notice => notice.Contains("already exist", StringComparison.Ordinal));
        Assert.Equal(NoticeAction.RunAgainAndReplace, second.ActionOf(existing));
    }

    [Fact]
    public async Task Process_WithDamagedSongs_FailedNoticeOffersShowFailed_AndOtherNoticesOfferNothing()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.Equal(NoticeAction.ShowFailed, result.ActionOf(result.FailedNotice()));
        Assert.Equal(NoticeAction.None, result.ActionOf("Some other notice."));
    }

    [Fact]
    public async Task Process_WithASongLimit_DemoNoticeOffersBuy()
    {
        var result = await new BatchProcessor(songLimit: 1).RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        string demo = Assert.Single(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Equal(NoticeAction.Buy, result.ActionOf(demo));
    }

    [Fact]
    public async Task Preview_WithASongLimit_DemoNoticeOffersBuy()
    {
        var result = await new BatchProcessor(songLimit: 1).RunAsync(SettingsFor("Every 8 bars"), true, null, CancellationToken.None);

        string demo = Assert.Single(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Equal(NoticeAction.Buy, result.ActionOf(demo));
    }

    [Fact]
    public async Task Process_SecondRun_NoticeNamesTheOutputPage_AndTheSkippedSongsAreAlreadyThere()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        // The window has pages, not tabs: the notice names the gear, All settings, the Output page and the More menu as they are.
        Assert.Contains(second.Notices, notice => notice.Contains("under If file exists (the gear, All settings, Output page)", StringComparison.Ordinal)
            && notice.Contains("More > Delete results…", StringComparison.Ordinal));
        Assert.Equal([(SkipKind.AlreadyThere, 2)], SkipKinds.Count(second.Files));
    }

    [Fact]
    public async Task Progress_SendsEachFinishedSongWithItsReport_SoTheTableCanFillDuringTheRun()
    {
        var settings = SettingsFor("Every 8 bars");
        var finished = new List<FileReport>();
        var progress = new DirectProgress(snapshot =>
        {
            if (snapshot.FinishedFile != null)
            {
                lock (finished)
                {
                    finished.Add(snapshot.FinishedFile);
                }
            }
        });

        var result = await new BatchProcessor().RunAsync(settings, false, progress, CancellationToken.None);

        Assert.Equal(result.Files.Select(file => file.RelativePath).Order(), finished.Select(file => file.RelativePath).Order());
        Assert.All(finished, file => Assert.NotEqual(FileStatus.Processing, file.Status));
    }

    /// <summary>Reports at once on the calling thread, so the test sees every update without waiting.</summary>
    private sealed class DirectProgress(Action<BatchProgress> onReport) : IProgress<BatchProgress>
    {
        public void Report(BatchProgress value) => onReport(value);
    }

    [Fact]
    public async Task Process_SongsBeyondTheDemoLimit_AreCountedAsDemoLimit()
    {
        var settings = SettingsFor("Every 8 bars");

        var result = await new BatchProcessor(songLimit: 1).RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal([(SkipKind.DemoLimit, 1)], SkipKinds.Count(result.Files));
    }

    [Fact]
    public async Task Process_ReportThatCannotBeSaved_KeepsTheResults()
    {
        Directory.CreateDirectory(output);
        // A file where the report folder must go makes saving the report fail.
        File.WriteAllText(Path.Combine(output, ReportWriter.ReportsFolderName), "blocks the report folder");

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.Equal(2, result.Successful);
        Assert.Equal("", result.ReportFolder);
        Assert.Contains(result.Notices, notice => notice.StartsWith("The report could not be saved", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Process_LongSongName_KeepsPathsShort()
    {
        string longName = new string('L', 120) + ".gp";
        File.Copy(Path.Combine(input, "song.gp"), Path.Combine(input, longName));

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        var song = result.Files.Single(file => file.RelativePath == longName);
        Assert.Equal(FileStatus.Success, song.Status);
        var outputs = song.Parts.SelectMany(part => part.Outputs).ToList();
        Assert.All(outputs, path => Assert.True(File.Exists(path) && path.Length <= FileNamer.MaxPathLength, path));
    }

    [Fact]
    public async Task Preview_WritesNothing()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor(BuiltInPresets.DefaultPresetName), true, null, CancellationToken.None);

        Assert.False(Directory.Exists(output));
        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.True(song.Parts.Count > 0, song.Status + ": " + song.Reason);
    }

    [Fact]
    public async Task Cancel_StopsBeforeFiles()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, cancellation.Token);

        // The stop comes while the folder is still read, so no song is listed or written.
        Assert.True(result.WasCancelled);
        Assert.Empty(result.Files);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public void Cancel_InTheMiddleOfASong_MarksTheSongStoppedAndSaysHowMuchWasWritten()
    {
        using var cancellation = new CancellationTokenSource();
        // song.gp has 24 bars, so "Every 8 bars" makes 3 parts; the run is stopped once the first part is written.
        const double ProgressAfterFirstPart = 0.5;
        var processor = new SongProcessor(SettingsFor("Every 8 bars"), false, new HashSet<string>());

        var report = processor.Process(Path.Combine(input, "song.gp"), "song.gp", fraction =>
        {
            if (fraction > ProgressAfterFirstPart)
            {
                cancellation.Cancel();
            }
        }, cancellation.Token);

        Assert.Equal(FileStatus.Cancelled, report.Status);
        Assert.Equal("1 of 3 parts written before you stopped the run.", report.Reason);
        Assert.Equal([FileStatus.Success, FileStatus.Cancelled, FileStatus.Cancelled], report.Parts.Select(part => part.Status));
    }

    [Fact]
    public async Task Process_RemovingDrumsFromASongWithoutDrums_IsDoneButUnchanged()
    {
        string songs = Path.Combine(root, "no-drums");
        Directory.CreateDirectory(songs);
        File.Copy(Path.Combine(input, "song.gp"), Path.Combine(songs, "song.gp"));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songs;
        settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = TrackOperationKind.Remove, Rule = "Drums", When = OperationTiming.BeforeSplit });

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.Equal(DoneKind.Unchanged, song.DoneKind);
        Assert.Equal(1, result.Unchanged);
        Assert.Equal("Done, unchanged", StatusWords.Of(song.Status, song.DoneKind));
    }

    [Fact]
    public void Cancel_InTheMiddleOfAPreviewSong_SaysPartsAreReadyNotWritten()
    {
        using var cancellation = new CancellationTokenSource();
        var processor = new SongProcessor(SettingsFor("Every 8 bars"), true, new HashSet<string>());

        var report = processor.Process(Path.Combine(input, "song.gp"), "song.gp", fraction =>
        {
            if (fraction > 0.5)
            {
                cancellation.Cancel();
            }
        }, cancellation.Token);

        Assert.Equal(FileStatus.Cancelled, report.Status);
        Assert.Equal("1 of 3 parts ready before you stopped the run.", report.Reason);
        Assert.True(report.IsPartlyWritten);
    }

    [Fact]
    public async Task Process_ASheetThatCannotBeWritten_IsReportedAsSheetMissingAndTheOtherFilesStay()
    {
        string songs = Path.Combine(root, "sheet");
        Directory.CreateDirectory(songs);
        File.Copy(Path.Combine(input, "sub", "other.gp"), Path.Combine(songs, "other.gp"));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songs;
        settings.Sheets.MakeSheets = true;
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string pdfPath = planned.Files.Single().Parts.Single().Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        Directory.CreateDirectory(Path.GetDirectoryName(pdfPath)!);
        // A sheet of an earlier run that is still open in a PDF viewer: the new sheet cannot be written (a sharing violation).
        using var locked = new FileStream(pdfPath + PartWriter.TemporarySuffix, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single();
        var part = song.Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        Assert.Equal(1, part.SheetsMissing);
        Assert.Equal(DoneKind.SheetMissing, song.DoneKind);
        Assert.Equal(1, result.SheetsMissing);
        Assert.Contains(result.Notices, notice => notice.StartsWith("1 PDF sheet was not made", StringComparison.Ordinal));
        Assert.Contains(part.Outputs, path => path.EndsWith(".gp", StringComparison.OrdinalIgnoreCase) && File.Exists(path));
    }

    [Fact]
    public async Task Process_OnlyTheSheetIsMissingAndTheOtherFileIsThere_IsDoneWithTheSheetMissing()
    {
        string songs = Path.Combine(root, "sheet-only");
        Directory.CreateDirectory(songs);
        File.Copy(Path.Combine(input, "sub", "other.gp"), Path.Combine(songs, "other.gp"));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songs;
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        settings.Sheets.MakeSheets = true;
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string pdfPath = planned.Files.Single().Parts.Single().Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        using var locked = new FileStream(pdfPath + PartWriter.TemporarySuffix, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = result.Files.Single();
        var part = song.Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        Assert.Equal("", part.Reason);
        Assert.Equal(DoneKind.SheetMissing, song.DoneKind);
        Assert.Contains(result.Notices, notice => notice.StartsWith("1 PDF sheet was not made", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("already", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, SecondPass.PartsMade(result, countPlanned: false));
    }

    [Fact]
    public async Task MusicXmlAtSeveralSpeeds_NamesAMarkItLeavesOutOnce()
    {
        var withoutSpeedUp = await LeftOutNotices("notices", speedUp: false);
        var withSpeedUp = await LeftOutNotices("notices-speed-up", speedUp: true);

        Assert.Single(withoutSpeedUp);
        Assert.Equal(withoutSpeedUp, withSpeedUp);
    }

    private async Task<List<string>> LeftOutNotices(string name, bool speedUp)
    {
        string songs = Path.Combine(root, name);
        Directory.CreateDirectory(songs);
        var score = TestSongs.FromAlphaTex(":4 5.6{pm} 7.6 5.6 7.6 |");
        File.WriteAllBytes(Path.Combine(songs, "muted.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = Path.Combine(root, name + "-out");
        settings.Output.Format = OutputFormat.MusicXml;
        settings.Practice.Speeds = "70, 85, 100";
        settings.Practice.SpeedUpFile = speedUp;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(FileStatus.Success, part.Status);
        return [.. part.Warnings.Where(warning => warning.Contains("palm mute", StringComparison.Ordinal))];
    }

    [Fact]
    public async Task AcrossSongs_ASongFoundSkippedAfterItsRun_GetsALineInTheWindowLog()
    {
        string songs = Path.Combine(root, "across-log");
        Directory.CreateDirectory(songs);
        const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
        const string SilentBar = ":1 r";
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(
            TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} | {SilentBar} | {SilentBar} | {SilentBar} |")));
        var settings = SettingsFor(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = songs;
        settings.Run.ParallelFiles = false;
        var progress = new ListProgress();

        await new BatchProcessor().RunAsync(settings, false, progress, CancellationToken.None);

        Assert.Contains(progress.LogLines, line => line.StartsWith("Skipped: b.gp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Preview_LogLinesAndSummaryUseTheReadyWord()
    {
        var progress = new ListProgress();

        await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), true, progress, CancellationToken.None);

        Assert.Contains(progress.LogLines, line => line.StartsWith("Ready: song.gp", StringComparison.Ordinal));
        Assert.DoesNotContain(progress.LogLines, line => line.StartsWith("Done:", StringComparison.Ordinal));
    }

    /// <summary>Collects the log lines at once (Progress&lt;T&gt; would deliver them later).</summary>
    private sealed class ListProgress : IProgress<BatchProgress>
    {
        private readonly object gate = new();
        private readonly List<string> lines = [];

        public List<string> LogLines
        {
            get
            {
                lock (gate)
                {
                    return [.. lines];
                }
            }
        }

        public void Report(BatchProgress value)
        {
            if (value.LogLine is null)
            {
                return;
            }

            lock (gate)
            {
                lines.Add(value.LogLine);
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcrossSongs_ASongWhoseEveryPartIsTheSameMusicAsAnotherSong_IsSkippedInPreviewAndProcess(bool previewOnly)
    {
        string songs = Path.Combine(root, "across");
        Directory.CreateDirectory(songs);
        const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
        const string RiffTwoFretsUp = ":8 2.6 2.6 5.6 2.6 7.6 2.6 5.6 2.6";
        const string SilentBar = ":1 r";
        // The later song is the bigger file, so it is made first and only afterwards found to repeat song a's riff.
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(
            TestSongs.FromAlphaTex($"\\track \"Guitar\" {RiffTwoFretsUp} | {SilentBar} | {SilentBar} | {SilentBar} |")));
        var settings = SettingsFor(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = songs;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None);

        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.All(songB.Parts, part => Assert.Equal(FileStatus.Skipped, part.Status));
        Assert.Equal(FileStatus.Skipped, songB.Status);
        Assert.StartsWith("Same music as", songB.Reason, StringComparison.Ordinal);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(1, result.Successful);
        Assert.Contains(result.Notices, notice => notice.StartsWith("1 song added no new music", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SameMusicSong_OriginalWithTwoParts_SaysAndOneMorePart()
    {
        string songs = Path.Combine(root, "same-two-parts");
        Directory.CreateDirectory(songs);
        foreach (string name in new[] { "a.gp", "b.gp" })
        {
            File.WriteAllBytes(Path.Combine(songs, name), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8, 10, 12)));
        }

        var settings = SettingsFor("Every 4 bars");
        settings.Input.InputFolder = songs;
        settings.Library.SkipSameMusic = true;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.EndsWith(" and 1 more part.", songB.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DefaultPreset_RemovesDuplicates()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor(BuiltInPresets.DefaultPresetName), false, null, CancellationToken.None);

        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.Equal(FileStatus.Success, song.Status);
        int writtenBars = song.Parts.Where(part => part.Status == FileStatus.Success).Sum(part => CountBars(part.OriginalBars));
        Assert.True(writtenBars < 24);
    }

    [Fact]
    public async Task WholeSongToMidi_WritesOneMidiPerSong()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Whole song → MIDI"), false, null, CancellationToken.None);

        Assert.Equal(2, result.Successful);
        Assert.Single(Directory.GetFiles(Path.Combine(output, "song"), "*.mid"));
        Assert.Empty(Directory.GetFiles(Path.Combine(output, "song"), "*.gp"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASongWithAnAudioTrack_SaysThatThePartsDoNotHoldIt(bool hasAudioTrack)
    {
        string songFolder = Path.Combine(root, "audio");
        Directory.CreateDirectory(songFolder);
        var score = TestSongs.FromBarFrets(0, 2, 3, 5);
        if (hasAudioTrack)
        {
            score.BackingTrack = new AlphaTab.Model.BackingTrack { RawAudioFile = new AlphaTab.Core.EcmaScript.Uint8Array(new byte[] { 1, 2, 3 }) };
        }

        File.WriteAllBytes(Path.Combine(songFolder, "band.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = SettingsFor("Every 8 bars");
        settings.Input.InputFolder = songFolder;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var warnings = Assert.Single(result.Files).Warnings;
        Assert.Equal(hasAudioTrack, warnings.Contains("The parts do not hold the song's audio track."));
    }

    private static int CountBars(string ranges)
    {
        int total = 0;
        foreach (string range in ranges.Split(", ", StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = range.Split('-').Select(int.Parse).ToArray();
            total += ends.Length == 1 ? 1 : ends[1] - ends[0] + 1;
        }

        return total;
    }

    private const string LaterGuitar = "\\track \"Guitar\" :4 0.6 12.1 5.3 r |";
    private const string LaterBass = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 r r |";

    private static string LaterDrums(string hits) => $"\\track \"Drums\" \\instrument percussion :4 {hits} |";

    /// <summary>Writes one song per list of tracks into its own input folder and gives settings that save each whole.</summary>
    private WizardSettings LaterChangeSettings(params string[][] songs)
    {
        string folder = Path.Combine(root, "later");
        Directory.CreateDirectory(folder);
        for (int index = 0; index < songs.Length; index++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"song{index}.gp"), TestSongs.ToGuitarProBytes(Tracks.TrackSongs.Build(songs[index])));
        }

        var settings = SettingsFor("Whole song → Guitar Pro");
        settings.Input.InputFolder = folder;
        return settings;
    }

    private static void AddLaterChange(WizardSettings settings, TrackOperationKind kind, string rule) =>
        settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = kind, Rule = rule, When = OperationTiming.AfterSplit });

    private static async Task<List<PartReport>> PartsOf(WizardSettings settings, bool previewOnly)
    {
        var result = await new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None);
        return result.Files.SelectMany(file => file.Parts).ToList();
    }

    [Fact]
    public async Task AChangeAfterTheSplit_ThatLeavesAFamilyNoTrack_SkipsItsPartInPreviewAsInProcess()
    {
        var settings = LaterChangeSettings([LaterGuitar, LaterBass, LaterDrums("36 38 42 r")]);
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        AddLaterChange(settings, TrackOperationKind.KeepOnly, "Guitars");

        var preview = await PartsOf(settings, previewOnly: true);
        var process = await PartsOf(settings, previewOnly: false);

        Assert.Equal([FileStatus.Pending, FileStatus.Skipped, FileStatus.Skipped], preview.Select(part => part.Status));
        Assert.Equal([FileStatus.Success, FileStatus.Skipped, FileStatus.Skipped], process.Select(part => part.Status));
        Assert.Equal(process.Select(part => part.Reason), preview.Select(part => part.Reason));
        Assert.EndsWith("Nothing to save for this part.", preview[1].Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATrackTakenOutAfterTheSplit_DoesNotNameTheFamilyFolder(bool previewOnly)
    {
        var settings = LaterChangeSettings([LaterGuitar, LaterDrums("36 38 42 r")]);
        settings.Output.FolderPerInstrument = true;
        AddLaterChange(settings, TrackOperationKind.Remove, "Drums");

        var part = Assert.Single(await PartsOf(settings, previewOnly));

        Assert.Equal("Guitar", part.Tracks);
        string folder = $"{Path.DirectorySeparatorChar}Guitars{Path.DirectorySeparatorChar}";
        Assert.Contains(folder, Assert.Single(part.Outputs), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AcrossSongs_ComparesTheMusicThatIsLeftAfterTheLaterChanges()
    {
        var settings = LaterChangeSettings([LaterGuitar, LaterDrums("36 38 42 r")], [LaterGuitar, LaterDrums("42 36 r 38")]);
        settings.Duplicates.AcrossSongs = true;
        AddLaterChange(settings, TrackOperationKind.Remove, "Drums");

        await PartsOf(settings, previewOnly: false);

        Assert.Single(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALaterChangeThatFailsForOneGroup_LeavesTheOtherGroupsAsTheyAre(bool previewOnly)
    {
        var settings = LaterChangeSettings([LaterGuitar, LaterBass]);
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        // The bass notes lie below the lowest range.
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = TrackOperationKind.SplitByPitch,
            Rule = "All",
            PitchRanges = "E2-B3, C4-C7",
            When = OperationTiming.AfterSplit,
        });

        var parts = await PartsOf(settings, previewOnly);

        Assert.Equal([previewOnly ? FileStatus.Pending : FileStatus.Success, FileStatus.Failed], parts.Select(part => part.Status));
        Assert.Contains("outside every note range", parts[1].Reason, StringComparison.Ordinal);
    }
}
