using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Export;

/// <summary>Delete results moves only what a report vouches for; every other file is the user's own and stays.</summary>
public sealed class OutputCleanerOwnFilesTests : IDisposable
{
    private const string Run = "2026-10-03_12-00-00";
    private const string StartedLine = @"2026-10-03 12:00:00  Process started. Preset: Whole song. Input: C:\Songs";

    private readonly TempFolder temp = new("clean-own");
    private readonly string input;
    private readonly string output;
    private readonly string part;
    private readonly string midi;

    public OutputCleanerOwnFilesTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        part = NewFile(Path.Combine("Song", "Song - 01.gp"));
        midi = NewFile(Path.Combine("Song", "Song - 01.mid"));
        Listed(part);
        Listed(midi);
    }

    public void Dispose() => temp.Dispose();

    private string RunFolder(string run = Run) => Path.Combine(output, "_reports", run);

    private string ListPath => Path.Combine(RunFolder(), WrittenLines.FileName);

    private void Listed(string file, string run = Run) => WrittenLines.Add(RunFolder(run), output, file);

    private string NewFile(string name, string content = "x")
    {
        string path = Path.Combine(output, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>Stands in for the Recycle Bin, so the tests never put files in the real one.</summary>
    private static string RemoveFile(string path)
    {
        try
        {
            File.Delete(path);
            return "";
        }
        catch (IOException error)
        {
            return error.Message;
        }
    }

    private static string RemoveFiles(IReadOnlyList<string> paths) =>
        paths.Select(RemoveFile).FirstOrDefault(problem => problem.Length > 0) ?? "";

    private CleanResult Clean(CleanPlan? plan = null) => OutputCleaner.Clean(plan ?? OutputCleaner.Plan(output, input), RemoveFiles, RemoveFile);

    private static void MoveTimeByOneHour(string file) => File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddHours(1));

    [Fact]
    public void Clean_FilesNoReportNames_StayAndTheQuestionCountsThem()
    {
        string[] mine = [NewFile(Path.Combine("Song", "My tab.gp")), NewFile("Sheet music.pdf"), NewFile("score.musicxml"), NewFile("notes.txt")];

        var plan = OutputCleaner.Plan(output, input);
        string question = plan.Question();
        Clean(plan);

        Assert.Contains("4 other Guitar Pro, MIDI, PDF, MusicXML or text files are kept: no report names them, or they were changed later.", question);
        Assert.All(mine, file => Assert.True(File.Exists(file), file));
        plan.HasRecycleBin = false;
        Assert.Contains("4 other Guitar Pro, MIDI, PDF, MusicXML or text files are kept", plan.Question());
    }

    [Fact]
    public void Clean_NamedMusicXmlAndTextTab_AreMovedAndCounted_FromTwoRuns()
    {
        string musicXml = NewFile("Song.musicxml");
        string textTab = NewFile("Song.txt");
        Listed(musicXml);
        Listed(textTab, "2026-10-04_09-00-00");

        var plan = OutputCleaner.Plan(output, input);
        Clean(plan);

        Assert.Contains("(Guitar Pro, MIDI, MusicXML, text tab)", plan.Question());
        Assert.False(File.Exists(musicXml));
        Assert.False(File.Exists(textTab));
        Assert.False(Directory.Exists(Path.Combine(output, "_reports")));
    }

    [Fact]
    public void Clean_ANamedFileThatWasChangedLater_Stays()
    {
        File.WriteAllText(midi, "saved again in the Editor");

        Clean();

        Assert.True(File.Exists(midi));
        Assert.False(File.Exists(part));
    }

    [Fact]
    public void Plan_TheSameBytesAtAnotherTimeAreUntouched_OtherBytesOfTheSameSizeAreNot()
    {
        MoveTimeByOneHour(part);
        File.WriteAllText(midi, "y");
        MoveTimeByOneHour(midi);

        var plan = OutputCleaner.Plan(output, input);

        Assert.Contains(part, plan.Files);
        Assert.DoesNotContain(midi, plan.Files);
    }

    [Fact]
    public void Plan_AFileWhoseTimeFitsIsNotRead_AndOneThatCannotBeReadStays()
    {
        MoveTimeByOneHour(midi);
        using var first = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.None);
        using var second = new FileStream(midi, FileMode.Open, FileAccess.Read, FileShare.None);

        var plan = OutputCleaner.Plan(output, input);

        Assert.Contains(part, plan.Files);
        Assert.DoesNotContain(midi, plan.Files);
    }

    [Fact]
    public void Plan_AListThatCannotBeRead_LeavesItsFiles()
    {
        using var holder = new FileStream(ListPath, FileMode.Open, FileAccess.Read, FileShare.None);

        var plan = OutputCleaner.Plan(output, input);

        Assert.Empty(plan.Files);
    }

    [Fact]
    public void Clean_AReportThatCouldNotBeRead_Stays()
    {
        string other = NewFile("Other.gp");
        Listed(other, "2026-10-04_09-00-00");
        CleanPlan plan;
        using (new FileStream(ListPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            plan = OutputCleaner.Plan(output, input);
        }

        Clean(plan);

        Assert.True(File.Exists(ListPath));
        Assert.True(File.Exists(part));
        Assert.False(File.Exists(other));
        Assert.False(Directory.Exists(RunFolder("2026-10-04_09-00-00")));
    }

    [Fact]
    public void Plan_AListWithHalfALastLine_IsReadWithoutThatLine()
    {
        string half = NewFile("Half.gp");
        Listed(half);
        File.WriteAllText(ListPath, File.ReadAllText(ListPath)[..^3]);

        var plan = OutputCleaner.Plan(output, input);

        Assert.DoesNotContain(half, plan.Files);
        Assert.Contains(midi, plan.Files);
    }

    [Fact]
    public void Clean_ALockedFileMovesTheNextTime_TogetherWithItsReports()
    {
        using (new FileStream(midi, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Clean();
        }

        Assert.True(File.Exists(ListPath));
        var second = Clean();

        Assert.Empty(second.NotMoved);
        Assert.False(File.Exists(midi));
        Assert.False(Directory.Exists(Path.Combine(output, "_reports")));
    }

    [Fact]
    public void Clean_SaveFolderGoesAway_KeepsTheReports_AlsoWhenItIsBackAtOnce()
    {
        var plan = OutputCleaner.Plan(output, input);
        string away = output + "-away";

        var result = OutputCleaner.Clean(
            plan,
            group =>
            {
                Directory.Move(output, away);
                return "gone";
            },
            RemoveFile,
            new DirectProgress(() =>
            {
                if (Directory.Exists(away))
                {
                    Directory.Move(away, output);
                }
            }));

        Assert.Equal(0, result.Removed);
        Assert.True(result.FolderGone);
        Assert.Equal(plan.TotalFiles, result.NotReached);
        Assert.Empty(result.NotMoved);
        Assert.True(File.Exists(ListPath));
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData(@"docs\manual\guide.md")]
    public void TheDocumentsNameTheListOfWrittenFiles(string document)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        string text = File.ReadAllText(Path.Combine(folder!.FullName, document));

        Assert.Contains(ReportWriter.WrittenFilesName, text);
    }

    private sealed class DirectProgress(Action onReport) : IProgress<int>
    {
        public void Report(int value) => onReport();
    }

    /// <summary>A report as 2.10.0 and older wrote it: report.csv and log.txt, no list, written after the files.</summary>
    private void OldReport(IReadOnlyList<string> logLines, params string[] outputs)
    {
        File.Delete(ListPath);
        var saved = new PartReport { Status = FileStatus.Success, Outputs = [.. outputs] };
        ReportWriter.Write(RunFolder(), [new FileReport { RelativePath = "Song.gp", Status = FileStatus.Success, Parts = [saved] }], logLines);
    }

    [Fact]
    public void Plan_AReportWithoutTheList_VouchesForFilesNotChangedAfterIt()
    {
        string skipped = NewFile("Skipped.gp");
        OldReport([StartedLine], part, midi, PartWriter.SkippedOutputText(skipped));
        File.SetLastWriteTimeUtc(midi, DateTime.UtcNow.AddMinutes(10));

        var plan = OutputCleaner.Plan(output, input);

        Assert.Contains(part, plan.Files);
        Assert.DoesNotContain(midi, plan.Files);
        Assert.DoesNotContain(skipped, plan.Files);
    }

    [Fact]
    public void Plan_AReportOfAWatchSessionWithoutTheList_VouchesForNoFile()
    {
        OldReport([StartedLine, StartedLine], part, midi);

        var plan = OutputCleaner.Plan(output, input);

        Assert.Empty(plan.Files);
    }
}
