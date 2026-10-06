using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests;

/// <summary>Safety nets: safe saving, crash logs, file size and disk space limits.</summary>
public class RobustnessTests
{
    [Fact]
    public void SafeFile_ReplacesTheOldFileAndLeavesNoTemporaryFile()
    {
        using var temp = new TempFolder("safe");
        string path = Path.Combine(temp.Path, "a.txt");
        File.WriteAllText(path, "old");

        SafeFile.WriteAllText(path, "new", new UTF8Encoding(false));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void SafeFile_KeepsTheOldFileWhenSavingFails()
    {
        using var temp = new TempFolder("safe");
        string path = Path.Combine(temp.Path, "a.txt");
        File.WriteAllText(path, "old");

        // A locked file cannot be replaced, so the save fails after the temporary file was written.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<Exception>(() => SafeFile.WriteAllText(path, "new", new UTF8Encoding(false)));
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void CrashLog_SavesTheDetailsAndKeepsOnlyTheNewestLogs()
    {
        using var temp = new TempFolder("crash");
        string oldFolder = CrashLog.Folder;
        CrashLog.Folder = temp.Path;
        try
        {
            for (int count = 0; count < CrashLog.LogsToKeep + 3; count++)
            {
                File.WriteAllText(Path.Combine(temp.Path, $"problem-2000-01-01_00-00-{count:00}-000.txt"), "old");
            }

            string path = CrashLog.Write(new InvalidOperationException("Test problem"), "test");

            Assert.Contains("Test problem", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Equal(CrashLog.LogsToKeep, Directory.GetFiles(temp.Path).Length);
            Assert.True(File.Exists(path));
        }
        finally
        {
            CrashLog.Folder = oldFolder;
        }
    }

    [Fact]
    public async Task FileTooBigToBeASong_FailsWithAClearReason()
    {
        using var temp = new TempFolder("big");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        using (var big = File.Create(Path.Combine(input, "huge.gp")))
        {
            // Only the length is set; no 200 MB of data are written.
            big.SetLength(ScoreReader.LargestSongFileBytes + 1);
        }

        var settings = BuiltInPresets.Create("Whole song → MIDI");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        var file = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("too big to be a song", file.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void DiskSpace_NoProblemOnADriveWithRoom()
    {
        Assert.Equal("", DiskSpace.ProblemFor(Path.GetTempPath()));
        Assert.Equal("", DiskSpace.ProblemFor(@"\\server\share\songs"));
    }
}
