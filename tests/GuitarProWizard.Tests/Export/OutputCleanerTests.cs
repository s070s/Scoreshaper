using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Export;

public sealed class OutputCleanerTests : IDisposable
{
    private readonly TempFolder temp = new("clean");
    private readonly string input;
    private readonly string output;

    public OutputCleanerTests()
    {
        input = Path.Combine(root, "in");
        output = Path.Combine(root, "out");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(Path.Combine(output, "Song", "Guitars"));
        Directory.CreateDirectory(Path.Combine(output, "_reports", "2026-10-03_12-00-00"));
        File.WriteAllText(Path.Combine(output, "Song", "Guitars", "Song - 01.gp"), "x");
        File.WriteAllText(Path.Combine(output, "Song", "Song - 01.mid"), "x");
        File.WriteAllText(Path.Combine(output, "Song", "Song - 02.gp.partial"), "x");
        Listed(Path.Combine(output, "Song", "Guitars", "Song - 01.gp"));
        Listed(Path.Combine(output, "Song", "Song - 01.mid"));
        File.WriteAllText(Path.Combine(output, "notes.txt"), "mine");
    }

    public void Dispose() => temp.Dispose();

    private string root => temp.Path;

    /// <summary>Names a file of the save folder in the list of a run, as that run would have.</summary>
    private void Listed(string file) => WrittenLines.Add(Path.Combine(output, "_reports", "2026-10-03_12-00-00"), output, file);

    private string OneListedPdf(string name)
    {
        string folder = Path.Combine(root, name);
        Directory.CreateDirectory(folder);
        string pdf = Path.Combine(folder, "a.pdf");
        File.WriteAllText(pdf, "x");
        WrittenLines.Add(Path.Combine(folder, "_reports", "run"), folder, pdf);
        return folder;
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

    /// <summary>Stands in for the Recycle Bin's group call: removes every file it can and names the first problem.</summary>
    private static string RemoveFiles(IReadOnlyList<string> paths) =>
        paths.Select(RemoveFile).FirstOrDefault(problem => problem.Length > 0) ?? "";

    [Fact]
    public void Plan_AFolderThatCannotBeOpened_IsNamedAndTheOtherFilesArePlanned()
    {
        string locked = Path.Combine(output, "Song", "Guitars");

        var plan = OutputCleaner.Plan(output, input, filesIn: folder =>
            folder == locked ? throw new UnauthorizedAccessException() : Directory.GetFiles(folder));

        Assert.Equal("", plan.Problem);
        Assert.Equal(2, plan.Files.Count);
        Assert.Equal([locked], plan.UnreadableFolders);
        string guitars = Path.Combine("Song", "Guitars");
        Assert.Contains($"1 folder could not be opened, so nothing in it is removed: {guitars}.", plan.Question());
    }

    [Fact]
    public void Clean_MovesOutputsReportsAndEmptyFolders_KeepsOtherFiles()
    {
        var plan = OutputCleaner.Plan(output, input);

        var result = OutputCleaner.Clean(plan, RemoveFiles, RemoveFile);

        Assert.Equal(4, result.Removed);
        Assert.Empty(result.NotMoved);
        Assert.False(result.DeletedForGood);
        Assert.True(plan.HasReports);
        Assert.False(Directory.Exists(Path.Combine(output, "_reports")));
        Assert.False(Directory.Exists(Path.Combine(output, "Song")));
        Assert.True(File.Exists(Path.Combine(output, "notes.txt")));
        Assert.True(Directory.Exists(output));
    }

    [Fact]
    public void Clean_AFolderTypedWithForwardSlashes_NotesThePathsAsWindowsWritesThem()
    {
        var plan = OutputCleaner.Plan(FolderPaths.Clean(output.Replace('\\', '/')), input);

        var result = OutputCleaner.Clean(plan, RemoveFiles, RemoveFile);

        Assert.NotEmpty(result.Moved);
        Assert.All(result.Moved, file => Assert.Equal(Path.GetFullPath(file.Path), file.Path));
    }

    [Fact]
    public void Clean_AlsoMovesTheMidiMadeForDragging_AndRemovesItsEmptyFolders()
    {
        string dragFolder = Path.Combine(output, DragMidi.FolderName, "Song");
        Directory.CreateDirectory(dragFolder);
        File.WriteAllText(Path.Combine(dragFolder, "Song - 03.mid"), "x");

        var plan = OutputCleaner.Plan(output, input);
        var result = OutputCleaner.Clean(plan, RemoveFiles, RemoveFile);

        Assert.Equal(2, plan.MidiCount);
        Assert.Equal(5, result.Removed);
        Assert.False(Directory.Exists(Path.Combine(output, DragMidi.FolderName)));
        Assert.True(File.Exists(Path.Combine(output, "notes.txt")));
    }

    [Fact]
    public void Clean_GivesEveryFileToTheRecycleBinMover_ReportsIncluded()
    {
        var plan = OutputCleaner.Plan(output, input);
        var given = new List<string>();

        OutputCleaner.Clean(plan, group =>
        {
            given.AddRange(group.Select(path => Path.GetFileName(path)));
            return RemoveFiles(group);
        }, RemoveFile);

        Assert.Equal(4, given.Count);
        Assert.Contains(WrittenLines.FileName, given);
        Assert.Contains("Song - 02.gp.partial", given);
    }

    [Fact]
    public void Clean_ReportsHowManyFilesAreDoneAfterEachGroup()
    {
        var plan = OutputCleaner.Plan(output, input);
        var done = new List<int>();

        OutputCleaner.Clean(plan, RemoveFiles, RemoveFile, new DirectProgress(count => done.Add(count)));

        Assert.Equal(4, plan.TotalFiles);
        // The reports go in a second call, after the files.
        Assert.Equal([3, 4], done);
    }

    [Fact]
    public void Clean_TheFolderGoesAway_NothingCountsAsDeleted()
    {
        var plan = OutputCleaner.Plan(output, input);

        var result = OutputCleaner.Clean(plan, group =>
        {
            Directory.Move(output, output + "-away");
            return "gone";
        }, RemoveFile);

        Assert.True(result.FolderGone);
        Assert.Equal(0, result.Removed);
        Assert.Empty(result.Moved);
        Assert.Empty(result.NotMoved);
        Assert.Equal(plan.TotalFiles, result.NotReached);
    }

    [Fact]
    public void Clean_TheFolderGoesAwayWhileOneFileIsRemoved_ThatFileIsNotNamed()
    {
        var plan = OutputCleaner.Plan(output, input);

        var result = OutputCleaner.Clean(plan, group => "busy", path =>
        {
            Directory.Move(output, output + "-away");
            return "in use";
        });

        Assert.True(result.FolderGone);
        Assert.Empty(result.NotMoved);
        Assert.Equal(plan.TotalFiles, result.NotReached);
    }

    [Fact]
    public void Clean_TheFolderGoesAwayInTheSecondGroup_KeepsTheFirstAndStartsNoThird()
    {
        string folder = Path.Combine(root, "pulled");
        Directory.CreateDirectory(folder);
        for (int number = 1; number <= 450; number++)
        {
            string file = Path.Combine(folder, $"part {number}.gp");
            File.WriteAllText(file, "x");
            WrittenLines.Add(Path.Combine(folder, "_reports", "run"), folder, file);
        }

        var plan = OutputCleaner.Plan(folder, input);
        int groups = 0;

        var result = OutputCleaner.Clean(plan, group =>
        {
            groups++;
            if (groups == 1)
            {
                return RemoveFiles(group);
            }

            Directory.Move(folder, folder + "-away");
            return "gone";
        }, RemoveFile);

        Assert.Equal(2, groups);
        Assert.Equal(200, result.Removed);
        Assert.Equal(plan.TotalFiles - 200, result.NotReached);
    }

    [Theory]
    [InlineData(1, "so 1 file was not deleted.")]
    [InlineData(29000, "so 29,000 files were not deleted.")]
    public void FolderGone_TheSentenceSaysHowManyStay(int notReached, string part) =>
        Assert.Contains(part, CleanResult.FolderGoneText(notReached));

    [Fact]
    public void Clean_ManyFiles_GoInGroupsOf200_AndStopBeforeTheNextGroup()
    {
        string folder = Path.Combine(root, "many");
        Directory.CreateDirectory(folder);
        for (int number = 1; number <= 450; number++)
        {
            string file = Path.Combine(folder, $"part {number}.gp");
            File.WriteAllText(file, "x");
            WrittenLines.Add(Path.Combine(folder, "_reports", "run"), folder, file);
        }

        var plan = OutputCleaner.Plan(folder, input);
        var groupSizes = new List<int>();
        using var stop = new CancellationTokenSource();

        var result = OutputCleaner.Clean(plan, group =>
        {
            groupSizes.Add(group.Count);
            if (groupSizes.Count == 2)
            {
                stop.Cancel();
            }

            return RemoveFiles(group);
        }, RemoveFile, cancellationToken: stop.Token);

        Assert.Equal([200, 200], groupSizes);
        Assert.True(result.WasStopped);
        Assert.Equal(400, result.Removed);
        Assert.Empty(result.NotMoved);
        Assert.Equal(50, plan.Files.Count(File.Exists));
    }

    private sealed class DirectProgress(Action<int> onReport) : IProgress<int>
    {
        public void Report(int value) => onReport(value);
    }

    [Fact]
    public void Clean_LockedFile_IsNamedAndTheOtherFilesAreStillMoved()
    {
        string locked = Path.Combine(output, "Song", "Song - 01.mid");
        var plan = OutputCleaner.Plan(output, input);
        using var holder = new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None);

        var result = OutputCleaner.Clean(plan, RemoveFiles, RemoveFile);

        // The report that names the locked file stays, so the next Delete results knows the file.
        Assert.Equal(2, result.Removed);
        var notMoved = Assert.Single(result.NotMoved);
        Assert.Equal(locked, notMoved.File);
        Assert.NotEmpty(notMoved.Reason);
        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(Path.Combine(output, "Song", "Guitars", "Song - 01.gp")));
    }

    [Fact]
    public void Clean_RecordsEveryMovedFileWithItsPathAndTime_ForUndo()
    {
        var plan = OutputCleaner.Plan(output, input);
        var before = DateTime.UtcNow;

        var result = OutputCleaner.Clean(plan, RemoveFiles, RemoveFile);

        Assert.Equal(result.Removed, result.Moved.Count);
        Assert.Contains(result.Moved, file => file.Path == Path.Combine(output, "Song", "Song - 01.mid"));
        Assert.All(result.Moved, file => Assert.InRange(file.MovedAt, before, DateTime.UtcNow));
    }

    [Fact]
    public void Clean_FileThatCannotBeMoved_IsNotRecordedAsMoved()
    {
        var plan = OutputCleaner.Plan(output, input);
        string locked = Path.Combine(output, "Song", "Song - 01.mid");

        var result = OutputCleaner.Clean(plan, group => "busy", path => path == locked ? "in use" : RemoveFile(path));

        Assert.DoesNotContain(result.Moved, file => file.Path == locked);
        Assert.Equal(result.Removed, result.Moved.Count);
    }

    [Fact]
    public void Clean_NotesTheWorldTimeBeforeAndAfterEachCall()
    {
        var clock = new SetClock();
        var start = clock.Now;
        var plan = OutputCleaner.Plan(output, input);

        var result = OutputCleaner.Clean(
            plan,
            group =>
            {
                clock.Now = start.AddMinutes(3);
                return RemoveFiles(group);
            },
            RemoveFile,
            clock: clock);

        Assert.All(result.Moved, file => Assert.Equal(DateTimeKind.Utc, file.MovedAt.Kind));
        var results = result.Moved.Where(file => !file.Path.Contains("_reports")).ToList();
        Assert.All(results, file => Assert.Equal(start.UtcDateTime, file.MovedAt));
        Assert.All(result.Moved, file => Assert.Equal(start.AddMinutes(3).UtcDateTime, file.MovedUntil));
    }

    [Fact]
    public void Clean_AFileTheFailedGroupCallMoved_KeepsTheStartOfThatCall()
    {
        var clock = new SetClock();
        var start = clock.Now;
        var plan = OutputCleaner.Plan(output, input);
        string movedByTheGroup = Path.Combine(output, "Song", "Song - 01.mid");

        var result = OutputCleaner.Clean(
            plan,
            group =>
            {
                File.Delete(movedByTheGroup);
                clock.Now = start.AddMinutes(3);
                return "busy";
            },
            RemoveFile,
            clock: clock);

        var early = result.Moved.Single(file => file.Path == movedByTheGroup);
        Assert.Equal(start.UtcDateTime, early.MovedAt);
        Assert.All(result.Moved.Where(file => file != early), file => Assert.Equal(start.AddMinutes(3).UtcDateTime, file.MovedAt));
    }

    /// <summary>A clock the test moves itself.</summary>
    private sealed class SetClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void Clean_DriveWithoutRecycleBin_DeletesForGoodAndNeverCallsTheMover()
    {
        var plan = OutputCleaner.Plan(output, input);
        plan.HasRecycleBin = false;

        var result = OutputCleaner.Clean(
            plan, group => throw new InvalidOperationException("The Recycle Bin must not be used."),
            path => throw new InvalidOperationException("The Recycle Bin must not be used."));

        Assert.True(result.DeletedForGood);
        Assert.Empty(result.Moved);
        Assert.Equal(4, result.Removed);
        Assert.False(Directory.Exists(Path.Combine(output, "Song")));
    }

    [Fact]
    public void Question_NamesGuitarProMidiPdfUnfinishedFilesAndTheReports()
    {
        File.WriteAllText(Path.Combine(output, "Song", "Song - 01.pdf"), "x");
        Listed(Path.Combine(output, "Song", "Song - 01.pdf"));

        var plan = OutputCleaner.Plan(output, input);

        Assert.StartsWith("Move 4 files (Guitar Pro, MIDI, PDF, unfinished) and the reports to the Recycle Bin?", plan.Question());
        Assert.Contains("Other files in that folder are kept", plan.Question());
    }

    [Fact]
    public void ActionText_NamesTheVerbAndTheSameNumberOfFilesAsTheQuestion()
    {
        File.WriteAllText(Path.Combine(output, "Song", "Song - 01.pdf"), "x");
        Listed(Path.Combine(output, "Song", "Song - 01.pdf"));

        var plan = OutputCleaner.Plan(output, input);

        Assert.Equal("Move 4 files", plan.ActionText());
    }

    [Fact]
    public void ActionText_OneFile_IsSingular()
    {
        string folder = OneListedPdf("single-action");

        Assert.Equal("Move 1 file", OutputCleaner.Plan(folder, input).ActionText());
    }

    [Fact]
    public void ActionText_OnlyReports_MovesTheReports()
    {
        string folder = Path.Combine(root, "reports-action");
        Directory.CreateDirectory(Path.Combine(folder, "_reports", "run"));
        File.WriteAllText(Path.Combine(folder, "_reports", "run", "report.csv"), "x");

        Assert.Equal("Move the reports", OutputCleaner.Plan(folder, input).ActionText());
    }

    [Fact]
    public void ActionText_DriveWithoutRecycleBin_SaysDelete()
    {
        var plan = OutputCleaner.Plan(output, input);
        plan.HasRecycleBin = false;

        Assert.Equal("Delete 3 files", plan.ActionText());
    }

    [Fact]
    public void Question_OneFileOfOneKind_IsSingular()
    {
        string folder = OneListedPdf("single");

        Assert.StartsWith("Move 1 file (PDF) and the reports to the Recycle Bin?", OutputCleaner.Plan(folder, input).Question());
    }

    [Fact]
    public void Question_OnlyReports_SaysSo()
    {
        string folder = Path.Combine(root, "reports-only");
        Directory.CreateDirectory(Path.Combine(folder, "_reports", "run"));
        File.WriteAllText(Path.Combine(folder, "_reports", "run", "report.csv"), "x");

        Assert.StartsWith("Move the reports to the Recycle Bin?", OutputCleaner.Plan(folder, input).Question());
    }

    [Fact]
    public void Question_DriveWithoutRecycleBin_SaysPlainlyThatTheFilesAreDeletedForGood()
    {
        var plan = OutputCleaner.Plan(output, input);
        plan.HasRecycleBin = false;

        string question = plan.Question();

        Assert.StartsWith("Delete 3 files (Guitar Pro, MIDI, unfinished) and the reports for good?", question);
        Assert.Contains("no Recycle Bin", question);
        Assert.Contains("cannot be brought back", question);
    }

    [Fact]
    public void Plan_RefusesWhenInputIsInsideOutput()
    {
        var plan = OutputCleaner.Plan(root, input);

        Assert.Contains("could delete your songs", plan.Problem);
        Assert.Throws<InvalidOperationException>(() => OutputCleaner.Clean(plan));
    }

    [Fact]
    public void Plan_RefusesSameFolderMissingFolderAndDrive()
    {
        Assert.NotEmpty(OutputCleaner.Plan(input, input).Problem);
        Assert.NotEmpty(OutputCleaner.Plan(Path.Combine(root, "missing"), input).Problem);
        Assert.Contains("whole drive", OutputCleaner.Plan(Path.GetPathRoot(root)!, input).Problem);
    }
}
