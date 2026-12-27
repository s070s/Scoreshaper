using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>After a normal run: the notice about files of a song from an earlier run that this run did not write again.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldFilesNoticeTests : IDisposable
{
    private const string EightBars = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | "
        + "5.5 2.4 4.4 5.4 | 2.3 4.3 2.2 3.2 | 7.5 4.4 6.4 7.4 | 4.3 6.3 4.2 5.2 |";
    private const string OldStart = "Old files of ";
    private const string EarlierVersion = "from an earlier version of ScoreShaper are still in the save folder";

    private readonly TempFolder temp = new("old-files");
    private readonly string input;
    private readonly string output;

    public OldFilesNoticeTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void WriteSong(string name, string? folder = null)
    {
        Directory.CreateDirectory(folder ?? input);
        // Each song has its own title, so two songs of one folder are never exact copies of each other.
        string tab = EightBars.Replace("\"Scale\"", $"\"{Path.GetFileNameWithoutExtension(name)}\"", StringComparison.Ordinal);
        File.WriteAllBytes(Path.Combine(folder ?? input, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(tab)));
    }

    private WizardSettings Settings(int barsPerPart, ExistingFileMode mode = ExistingFileMode.Overwrite, OutputFormat format = OutputFormat.GuitarPro)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = mode;
        settings.Output.Format = format;
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = barsPerPart;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings) =>
        new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

    private static bool SaysOldFiles(BatchResult result) =>
        result.Notices.Any(notice => notice.StartsWith(OldStart, StringComparison.Ordinal) || notice.Contains(EarlierVersion, StringComparison.Ordinal));

    private static string OldWarning(BatchResult result) =>
        Assert.Single(result.Files.Single().Warnings, warning => warning.StartsWith("Old files kept: ", StringComparison.Ordinal));

    private void RemoveTheLists()
    {
        foreach (string list in Directory.GetFiles(output, WrittenLines.FileName, SearchOption.AllDirectories))
        {
            File.Delete(list);
        }
    }

    [Fact]
    public async Task OtherPartLength_WithOverwrite_GivesTheNoticeWithTheNumberOfSongs()
    {
        WriteSong("Scale.gp");
        WriteSong("Other.gp");
        await Run(Settings(2));

        var result = await Run(Settings(4));

        Assert.Contains("Old files of 2 songs are still in the save folder, from a run with other settings", result.Notices);
    }

    [Theory]
    [InlineData(ExistingFileMode.Overwrite)]
    [InlineData(ExistingFileMode.Skip)]
    public async Task TheSameSettingsTwice_GivesNoNotice(ExistingFileMode mode)
    {
        WriteSong("Scale.gp");
        await Run(Settings(2, mode));

        var result = await Run(Settings(2, mode));

        Assert.False(SaysOldFiles(result));
    }

    [Theory]
    [InlineData(OutputFormat.GuitarProAndMidi)]
    [InlineData(OutputFormat.Midi)]
    public async Task OnlyAnotherKindOfFileOfTheSameParts_GivesNoNotice(OutputFormat second)
    {
        WriteSong("Scale.gp");
        await Run(Settings(2, ExistingFileMode.Skip));

        var result = await Run(Settings(2, ExistingFileMode.Skip, second));

        Assert.False(SaysOldFiles(result));
    }

    [Fact]
    public async Task ShorterPartsThenLonger_UnderSkip_NamesOnlyWhatTheRunDidNotPlan()
    {
        WriteSong("Scale.gp");
        await Run(Settings(2, ExistingFileMode.Skip));

        var result = await Run(Settings(4, ExistingFileMode.Skip));

        Assert.True(SaysOldFiles(result));
        string warning = OldWarning(result);
        Assert.Contains("Part 03", warning);
        Assert.Contains("Part 04", warning);
        Assert.DoesNotContain("Part 01", warning);
    }

    [Fact]
    public async Task LongerPartsThenShorter_UnderSkip_GivesTheNoticeAndTheOneAboutExistingFiles()
    {
        WriteSong("Scale.gp");
        await Run(Settings(4, ExistingFileMode.Skip));

        var result = await Run(Settings(2, ExistingFileMode.Skip));

        Assert.True(SaysOldFiles(result));
        Assert.Contains(result.Notices, notice => notice.StartsWith("1 song was skipped in full or in part because their files already exist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACutOffRunBefore_StillGivesTheNoticeByItsBars()
    {
        WriteSong("Scale.gp");
        var first = await Run(Settings(4, ExistingFileMode.Skip));
        File.Delete(Path.Combine(first.ReportFolder, ReportWriter.ReportFileName));
        File.Delete(Path.Combine(first.ReportFolder, ReportWriter.LogFileName));

        var result = await Run(Settings(2, ExistingFileMode.Skip));

        Assert.True(SaysOldFiles(result));
    }

    [Fact]
    public async Task TheSameSongNameFromAnotherSongsFolder_GivesNoNotice()
    {
        WriteSong("Scale.gp");
        await Run(Settings(2));
        string other = Path.Combine(temp.Path, "other");
        WriteSong("Scale.gp", other);
        var settings = Settings(4);
        settings.Input.InputFolder = other;

        var result = await Run(settings);

        Assert.False(SaysOldFiles(result));
    }

    [Fact]
    public async Task AReportOfAnEarlierVersion_WithOneMorePart_SaysSo()
    {
        WriteSong("Scale.gp");
        await Run(Settings(4));
        RemoveTheLists();

        var result = await Run(Settings(8));

        Assert.Contains("Files of 1 song from an earlier version of ScoreShaper are still in the save folder. This version can cut and name parts " +
            "in another way ({bpm} is now the tempo of the part), so old and new parts can be mixed. To have only new ones, use the three-dot button next to Process, then Delete results…, and run again.",
            result.Notices);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AWatchLogWithSeveralLines_CountsWhenTheyNameOneFolder(bool nameAnotherFolder, bool expected)
    {
        WriteSong("Scale.gp");
        var first = await Run(Settings(4));
        RemoveTheLists();
        string log = Path.Combine(first.ReportFolder, ReportWriter.LogFileName);
        string folder = nameAnotherFolder ? Path.Combine(temp.Path, "other") : input;
        File.AppendAllText(log, $"2026-10-03 12:00:00  Process started. Preset: Whole song. Input: {folder}{Environment.NewLine}");

        var result = await Run(Settings(8));

        Assert.Equal(expected, SaysOldFiles(result));
    }

    [Fact]
    public async Task ASongSavedAgainWithAnotherEnding_NamesTheFilesOfTheOldOne()
    {
        WriteSong("Scale.gp5");
        await Run(Settings(2));
        File.Delete(Path.Combine(input, "Scale.gp5"));
        WriteSong("Scale.gp");

        var result = await Run(Settings(4));

        Assert.True(SaysOldFiles(result));
    }
}
