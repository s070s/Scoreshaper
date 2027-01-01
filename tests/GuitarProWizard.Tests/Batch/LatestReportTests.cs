using GuitarProWizard.Core.Batch;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The newest report folder of a save folder, which is the last report after the app was started again.</summary>
public sealed class LatestReportTests
{
    private static string Report(string saveFolder, string name, bool hasReport = true)
    {
        string folder = Path.Combine(saveFolder, ReportWriter.ReportsFolderName, name);
        Directory.CreateDirectory(folder);
        if (hasReport)
        {
            File.WriteAllText(Path.Combine(folder, ReportWriter.ReportFileName), "");
        }

        return folder;
    }

    [Fact]
    public void WithoutReports_ThereIsNone()
    {
        using var temp = new TempFolder("no-reports");

        Assert.Equal("", ReportWriter.NewestReportFolder(temp.Path));
        Assert.Equal("", ReportWriter.NewestReportFolder(""));
        Assert.Equal("", ReportWriter.NewestReportFolder(Path.Combine(temp.Path, "gone")));
    }

    [Fact]
    public void TheNewestByNameIsTaken_AndForeignFoldersAreNot()
    {
        using var temp = new TempFolder("reports");
        string first = Report(temp.Path, "2026-12-01_10-00-00");
        Assert.Equal(first, ReportWriter.NewestReportFolder(temp.Path));
        string second = Report(temp.Path, "2026-12-02_09-00-00");
        Report(temp.Path, "my notes");
        Report(temp.Path, "2026-12-03_09-00-00", hasReport: false);

        Assert.Equal(second, ReportWriter.NewestReportFolder(temp.Path));
    }

    [Fact]
    public void TwoRunsInTheSameSecond_GetAFolderEach()
    {
        using var temp = new TempFolder("same-second");
        var started = new DateTime(2026, 12, 1, 10, 0, 0);

        string first = ReportWriter.CreateReportFolder(temp.Path, started);
        string second = ReportWriter.CreateReportFolder(temp.Path, started);
        string third = ReportWriter.CreateReportFolder(temp.Path, started);

        Assert.Equal("2026-12-01_10-00-00", Path.GetFileName(first));
        Assert.Equal("2026-12-01_10-00-00 (2)", Path.GetFileName(second));
        Assert.Equal("2026-12-01_10-00-00 (3)", Path.GetFileName(third));
    }

    [Fact]
    public void TheNumberedFolderOfASecondRun_IsAReportToo()
    {
        using var temp = new TempFolder("numbered-report");
        Report(temp.Path, "2026-12-01_10-00-00");
        string second = Report(temp.Path, "2026-12-01_10-00-00 (2)");
        Report(temp.Path, "2026-12-01_10-00-00 (old)");

        Assert.Equal(second, ReportWriter.NewestReportFolder(temp.Path));
    }

    [Fact]
    public void AFileInPlaceOfTheReportsFolder_IsAnErrorAsBefore()
    {
        using var temp = new TempFolder("reports-file");
        File.WriteAllText(Path.Combine(temp.Path, ReportWriter.ReportsFolderName), "x");

        Assert.Throws<IOException>(() => ReportWriter.CreateReportFolder(temp.Path, new DateTime(2026, 12, 1, 10, 0, 0)));
    }

    [Fact]
    public void TheWindow_LooksWhenTheLogOpens_AndAfterUndo()
    {
        string run = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("_ = FindLastReportAsync();\n        Dialogs.ShowDetails(this);", run);
        Assert.Contains("_ = FindLastReportAsync();", AppSource.Method(run, "private async Task UndoDeleteAsync("));
        Assert.Contains("Task.Run(() => ReportWriter.NewestReportFolder(saveFolder))", run);
    }
}
