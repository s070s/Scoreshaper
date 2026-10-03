using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Export;

public sealed class OutputCleanerTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gpw-clean-" + Guid.NewGuid().ToString("N"));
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
        File.WriteAllText(Path.Combine(output, "_reports", "2026-10-03_12-00-00", "report.csv"), "x");
        File.WriteAllText(Path.Combine(output, "notes.txt"), "mine");
    }

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void Clean_DeletesOutputsReportsAndEmptyFolders_KeepsOtherFiles()
    {
        var plan = OutputCleaner.Plan(output, input);

        int deleted = OutputCleaner.Clean(plan);

        Assert.Equal(3, deleted);
        Assert.True(plan.HasReports);
        Assert.False(Directory.Exists(Path.Combine(output, "_reports")));
        Assert.False(Directory.Exists(Path.Combine(output, "Song")));
        Assert.True(File.Exists(Path.Combine(output, "notes.txt")));
        Assert.True(Directory.Exists(output));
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
