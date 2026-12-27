using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Help;

public sealed class ProblemLogTextTests
{
    [Fact]
    public void ReadForSupport_ReturnsTheWholeLog()
    {
        using var temp = new TempFolder("problem-log-text");
        string path = Path.Combine(temp.Path, "problem-1.txt");
        File.WriteAllText(path, "Time: now\r\nSystem.InvalidOperationException: Test problem");

        string text = CrashLog.ReadForSupport(path);

        Assert.Contains("Test problem", text, StringComparison.Ordinal);
    }

    [Fact]
    public void FolderForSupport_LocalAppDataFolder_HidesTheUserName()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string folder = Path.Combine(localAppData, "ScoreShaper", "logs");

        Assert.Equal(@"%LocalAppData%\ScoreShaper\logs", CrashLog.FolderForSupport(folder));
    }

    [Fact]
    public void FolderForSupport_OtherFolder_StaysTheSame()
    {
        Assert.Equal(@"D:\Logs\ScoreShaper", CrashLog.FolderForSupport(@"D:\Logs\ScoreShaper"));
    }

    [Fact]
    public void ReadForSupport_NoLogSaved_SaysSoInsteadOfThrowing()
    {
        Assert.Equal("The problem log could not be saved.", CrashLog.ReadForSupport(""));
    }

    [Fact]
    public void ReadForSupport_LogGone_SaysSoInsteadOfThrowing()
    {
        using var temp = new TempFolder("problem-log-gone");

        string text = CrashLog.ReadForSupport(Path.Combine(temp.Path, "missing.txt"));

        Assert.Equal("The problem log could not be read.", text);
    }

    [Fact]
    public void HideUserFolder_ProfileFolder_BecomesUserProfileName()
    {
        string text = CrashLog.HideUserFolder(@"Could not read c:\users\Ann\Music\a.gp and D:\Songs", @"C:\Users\Ann");

        Assert.Equal(@"Could not read %UserProfile%\Music\a.gp and D:\Songs", text);
    }

    [Fact]
    public void TakeUnseenCloseLog_BackgroundCloseLog_IsReportedOnceAtTheNextStart()
    {
        using var temp = new TempFolder("problem-log-close");
        File.WriteAllText(Path.Combine(temp.Path, "problem-2026-12-14_10-00-00-000.txt"), $"Time: now\r\nWhere: {CrashLog.BackgroundCloseWhere}\r\n");

        string first = CrashLog.TakeUnseenCloseLog(temp.Path);
        string second = CrashLog.TakeUnseenCloseLog(temp.Path);

        Assert.EndsWith("problem-2026-12-14_10-00-00-000.txt", first, StringComparison.Ordinal);
        Assert.Equal("", second);
    }

    [Fact]
    public void TakeUnseenCloseLog_OrdinaryProblemLog_IsNotReported()
    {
        using var temp = new TempFolder("problem-log-ordinary");
        File.WriteAllText(Path.Combine(temp.Path, "problem-2026-12-14_10-00-00-000.txt"), "Time: now\r\nWhere: the window\r\n");

        Assert.Equal("", CrashLog.TakeUnseenCloseLog(temp.Path));
    }

    [Fact]
    public void TakeUnseenCloseLog_ALogOfATimeAhead_IsReportedOnce()
    {
        using var temp = new TempFolder("problem-log-ahead");
        string log = WriteCloseLog(temp.Path, "problem-2999-12-20_10-00-00-000.txt");
        File.SetLastWriteTimeUtc(log, new DateTime(2999, 12, 20, 10, 0, 0, DateTimeKind.Utc));

        Assert.Equal(log, CrashLog.TakeUnseenCloseLog(temp.Path));
        Assert.Equal("", CrashLog.TakeUnseenCloseLog(temp.Path));
    }

    [Fact]
    public void TakeUnseenCloseLog_ALogDatedBeforeTheOthers_IsReportedOnce()
    {
        using var temp = new TempFolder("problem-log-back");
        WriteCloseLog(temp.Path, "problem-2026-12-14_10-00-00-000.txt");
        CrashLog.TakeUnseenCloseLog(temp.Path);
        string log = WriteCloseLog(temp.Path, "problem-2025-01-01_10-00-00-000.txt");
        File.SetLastWriteTimeUtc(log, new DateTime(2025, 1, 1, 10, 0, 0, DateTimeKind.Utc));

        Assert.Equal(log, CrashLog.TakeUnseenCloseLog(temp.Path));
        Assert.Equal("", CrashLog.TakeUnseenCloseLog(temp.Path));
    }

    [Fact]
    public void TakeUnseenCloseLog_AfterAnEarlierVersion_ReportsNothing()
    {
        using var temp = new TempFolder("problem-log-earlier");
        WriteCloseLog(temp.Path, "problem-2026-12-14_10-00-00-000.txt");
        string marker = Path.Combine(temp.Path, "last-start.txt");
        File.WriteAllText(marker, "2025-01-01T10:00:00.0000000+02:00");
        File.SetLastWriteTimeUtc(marker, new DateTime(2025, 1, 1, 10, 0, 0, DateTimeKind.Utc));

        Assert.Equal("", CrashLog.TakeUnseenCloseLog(temp.Path));
    }

    private static string WriteCloseLog(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, $"Time: now\r\nWhere: {CrashLog.BackgroundCloseWhere}\r\n");
        return path;
    }

    [Fact]
    public void HasProblemLogs_CountsProblemFilesOnly()
    {
        using var temp = new TempFolder("problem-logs");
        File.WriteAllText(Path.Combine(temp.Path, "last-start.txt"), "2026-12-27");
        File.WriteAllText(Path.Combine(temp.Path, "sound.log"), "played");

        Assert.False(CrashLog.HasProblemLogs(temp.Path));
        Assert.False(CrashLog.HasProblemLogs(Path.Combine(temp.Path, "missing")));
        File.WriteAllText(Path.Combine(temp.Path, "problem-1.txt"), "Time: now");
        Assert.True(CrashLog.HasProblemLogs(temp.Path));
    }

}
