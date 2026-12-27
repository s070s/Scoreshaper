using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The names of a run: parts and songs that get one name, a zero-filled file and a save folder that is too deep.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunNameTests : IDisposable
{
    private const string TooDeepSentence =
        "The save folder is too deep: the file's path would be longer than 259 characters. Choose a shorter save folder.";

    // As long as a shortened name may be.
    private static readonly string LongName = new('a', 60);

    private readonly TempFolder temp = new("run-names");
    private readonly string input;
    private readonly string output;

    public RunNameTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(ExistingFileMode mode)
    {
        var settings = new WizardSettings();
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = mode;
        settings.Run.ParallelFiles = false;
        return settings;
    }

    // The number is in the middle, which a shortened name leaves out, so the two songs still get one name.
    private static string LongNameOf(string number) => LongName + number + LongName;

    // Longer than 60 letters, so the names are shortened; only the end tells the three songs apart.
    private const string LongStart = "Metallica-Battery-06-01-2026 - James Hetfield _ Lead Vocals and Guitar";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LongNamesThatDifferAtTheEnd_EachKeepTheirNumber(bool deepFolder)
    {
        var settings = Settings(ExistingFileMode.Skip);
        if (deepFolder)
        {
            settings.Output.OutputFolder = Path.Combine(temp.Path, new string('d', Math.Max(1, 140 - temp.Path.Length)));
        }

        string[] numbers = ["01", "02", "03"];
        foreach (string number in numbers)
        {
            AddSong($"{LongStart} - {number}", 1, 2, 3, 4);
        }

        var result = await Run(settings);

        var names = result.Files.SelectMany(file => file.Parts).SelectMany(part => part.Outputs)
            .Where(path => path.EndsWith(".gp", StringComparison.Ordinal)).Select(Path.GetFileNameWithoutExtension).ToList();
        Assert.Equal(3, names.Count);
        Assert.All(names, name => Assert.DoesNotContain("(2)", name, StringComparison.Ordinal));
        Assert.All(numbers, number => Assert.Single(names, name => name!.Contains($"- {number} - 01", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ASongThatAnOlderVersionSavedUnderTheFirstLetters_IsNotMadeAgain()
    {
        string fullName = $"{LongStart} - 01";
        string oldName = FileNamer.Shorten(fullName, FileNamer.MaxSongNameLength);
        string newName = FileNamer.ShortenKeepingEnd(fullName, FileNamer.MaxSongNameLength);
        var settings = Settings(ExistingFileMode.Skip);
        AddSong(fullName, 1, 2, 3, 4);
        await Run(settings);
        MakeAsTheOlderVersionDid(newName, oldName);
        string[] before = SavedSongFiles();

        await Run(settings);

        Assert.Equal(before, SavedSongFiles());
    }

    private string[] SavedSongFiles() => [.. Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];

    // Renames the results and the report to the old name, and takes away the list that older versions did not write.
    private void MakeAsTheOlderVersionDid(string newName, string oldName)
    {
        foreach (string list in Directory.GetFiles(output, WrittenLines.FileName, SearchOption.AllDirectories))
        {
            File.Delete(list);
        }

        foreach (string report in Directory.GetFiles(Path.Combine(output, ReportWriter.ReportsFolderName), "*", SearchOption.AllDirectories))
        {
            File.WriteAllText(report, File.ReadAllText(report).Replace(newName, oldName, StringComparison.Ordinal));
        }

        foreach (string file in Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories))
        {
            string renamed = file.Replace(newName, oldName, StringComparison.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(renamed)!);
            File.Move(file, renamed, overwrite: true);
        }
    }

    private void AddSong(string name, params int[] fretPerBar) =>
        File.WriteAllBytes(Path.Combine(input, name + ".gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(fretPerBar)));

    private static async Task<BatchResult> Run(WizardSettings settings, IReadOnlyCollection<string>? onlyFiles = null) =>
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, onlyFiles);

    private string[] SongFilesWritten() => Directory.Exists(output)
        ? [.. Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase)]
        : [];

    private static int FirstFret(string path) =>
        (int)ScoreReader.LoadFile(path).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].Fret;

    [Fact]
    public async Task TwoSectionsWithOneName_ThreeRunsWithOverwrite_KeepTheSameFiles()
    {
        const string Verse = "0.6 0.6 0.6 0.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | ";
        const string OtherVerse = "5.6 5.6 5.6 5.6 | 6.6 6.6 6.6 6.6 | 7.6 7.6 7.6 7.6 | 8.6 8.6 8.6 8.6 | ";
        var song = TestSongs.FromAlphaTex($"\\title \"T\" . \\section \"Verse\" :4 {Verse}\\section \"Verse\" {OtherVerse}");
        File.WriteAllBytes(Path.Combine(input, "riff.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = Settings(ExistingFileMode.Overwrite);
        settings.Split.Method = SplitMethod.BySections;
        settings.Output.FileNameTemplate = "{song} - {section}";

        await Run(settings);
        string[] first = SongFilesWritten();
        await Run(settings);
        await Run(settings);

        Assert.Equal(["riff - Verse (2).gp", "riff - Verse.gp"], first.Select(Path.GetFileName));
        Assert.Equal(first, SongFilesWritten());
    }

    [Fact]
    public async Task TwoSongsWithOneName_AreNumberedByTheirOrder_AndASecondRunWithSkipWritesNothing()
    {
        AddSong(LongNameOf("1"), 1, 2);
        // The bigger file is started first.
        AddSong(LongNameOf("2"), [.. Enumerable.Range(0, 40).Select(bar => 3 + (bar % 5))]);
        var settings = Settings(ExistingFileMode.Skip);
        settings.Split.Method = SplitMethod.WholeSong;

        await Run(settings);
        string[] first = SongFilesWritten();
        await Run(settings);

        Assert.Equal(2, first.Length);
        Assert.Equal(first, SongFilesWritten());
        Assert.Equal(1, FirstFret(first.Single(path => !path.EndsWith("(2).gp", StringComparison.Ordinal))));
    }

    [Fact]
    public async Task AFileThatAReportNamesForAnotherSong_IsNotWrittenOverInALaterRun()
    {
        AddSong(LongNameOf("2"), 3, 4);
        var settings = Settings(ExistingFileMode.Overwrite);
        settings.Split.Method = SplitMethod.WholeSong;
        await Run(settings);
        string theirs = Assert.Single(SongFilesWritten());
        AddSong(LongNameOf("1"), 1, 2);

        await Run(settings, [LongNameOf("1") + ".gp"]);

        Assert.Equal(3, FirstFret(theirs));
        Assert.Equal(2, SongFilesWritten().Length);
    }

    /// <summary>Two-bar parts named by the song's title alone, so two versions of one riff get the same names.</summary>
    private WizardSettings VersionSettings(ExistingFileMode mode)
    {
        var settings = Settings(mode);
        settings.Split.BarsPerPart = 2;
        settings.Split.MinimumBarsPerPart = 1;
        settings.Output.FolderPerSong = false;
        settings.Output.FileNameTemplate = "{title} - {part:00}";
        return settings;
    }

    [Fact]
    public async Task LongSongNameInADeepFolder_EveryPartKeepsItsNumber()
    {
        AddSong(new string('n', 60), 1, 2, 3, 4);
        var settings = VersionSettings(ExistingFileMode.Overwrite);
        settings.Output.FileNameTemplate = "{song} - {part:00}";
        settings.Output.OutputFolder = LongPaths.FolderOfLength(temp.Path, 200);

        await Run(settings);

        var names = Directory.GetFiles(settings.Output.OutputFolder, "*.gp").Order(StringComparer.OrdinalIgnoreCase)
            .Select(path => Path.GetFileNameWithoutExtension(path)).ToList();
        Assert.Equal(2, names.Count);
        Assert.EndsWith(" - 01", names[0]);
        Assert.EndsWith(" - 02", names[1]);
    }

    [Theory]
    [InlineData("a", "b", false)]
    [InlineData("b", "a", false)]
    [InlineData("a", "b", true)]
    public async Task ALaterVersionOfASong_WithSkip_IsSavedWholeAndAThirdRunWritesNothing(string first, string later, bool onlyTheLater)
    {
        AddSong(first, 1, 2, 3, 4);
        var settings = VersionSettings(ExistingFileMode.Skip);
        await Run(settings);
        AddSong(later, 5, 6, 7, 8, 9, 10);

        await Run(settings, onlyTheLater ? [later + ".gp"] : null);
        string[] second = SongFilesWritten();
        await Run(settings);

        // The two names the first version has get a number; the third part's name is free.
        Assert.Equal(5, second.Length);
        Assert.Equal(2, second.Count(path => path.EndsWith(" (2).gp", StringComparison.Ordinal)));
        Assert.Equal(second, SongFilesWritten());
    }

    [Fact]
    public async Task ARenamedSong_WithSkip_MakesNoNewFile()
    {
        AddSong("a", 1, 2, 3, 4);
        var settings = VersionSettings(ExistingFileMode.Skip);
        await Run(settings);
        string[] first = SongFilesWritten();
        File.Move(Path.Combine(input, "a.gp"), Path.Combine(input, "renamed.gp"));

        await Run(settings);

        Assert.Equal(first, SongFilesWritten());
    }

    [Fact]
    public async Task ALaterVersionOfASong_WithSkip_CountsForTheLargeRunQuestion()
    {
        AddSong("a", 1, 2, 3, 4);
        var settings = VersionSettings(ExistingFileMode.Skip);
        await Run(settings);
        AddSong("b", 5, 6, 7, 8);
        int questions = 0;
        var guard = new RunSizeGuard(1, _ => { questions++; return true; }, () => { });

        using (guard.Use())
        {
            await Run(settings);
        }

        Assert.Equal(1, questions);
    }

    [Fact]
    public async Task Skip_WritesAZeroFilledPartAgain_AndLeavesAFileWithOtherContent()
    {
        AddSong("riff", 1, 2);
        var settings = Settings(ExistingFileMode.Skip);
        settings.Split.Method = SplitMethod.WholeSong;
        await Run(settings);
        string part = Assert.Single(SongFilesWritten());
        string midi = Path.ChangeExtension(part, ".mid");
        File.WriteAllBytes(part, new byte[200]);
        File.WriteAllText(midi, "my own notes");

        await Run(settings);

        Assert.Equal(1, FirstFret(part));
        Assert.Equal("my own notes", File.ReadAllText(midi));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASaveFolderThatIsTooDeep_FailsTheSongWithTheReason_AndWritesNoFileOfIt(bool previewOnly)
    {
        AddSong("A song with a name of some length", 1, 2);
        var settings = Settings(ExistingFileMode.Overwrite);
        settings.Output.OutputFolder = LongPaths.FolderOfLength(temp.Path, 245);

        var result = await new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None);

        var file = result.Files.Single();
        Assert.Equal((FileStatus.Failed, TooDeepSentence), (file.Status, file.Reason));
        Assert.Empty(Directory.GetFiles(settings.Output.OutputFolder, "*.gp", SearchOption.AllDirectories));
    }
}
