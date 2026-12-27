using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Names that a spreadsheet would run as a formula stand in report.csv as plain text, and Delete results still reads them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ReportFormulaTests : IDisposable
{
    private static readonly string[] Songs = ["'a.gp", "-Intro-.gp", "=1.gp"];

    private readonly TempFolder temp = new("report-formula");

    public void Dispose() => temp.Dispose();

    private string Input => Path.Combine(temp.Path, "in");

    private string Output => Path.Combine(temp.Path, "out");

    /// <summary>Splits the three songs by their sections and gives back the path of the report.</summary>
    private async Task<string> RunAsync()
    {
        Directory.CreateDirectory(Input);
        const string Sections = "\\section \"=1+1\" :1 0.3 | 1.3 | 2.3 | 3.3 | \\section \"Verse\" 4.3 | 5.3 | 6.3 | 7.3 |";
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . " + Sections));
        foreach (string name in Songs)
        {
            File.WriteAllBytes(Path.Combine(Input, name), song);
        }

        var settings = BuiltInPresets.Create("Practice parts by section");
        settings.Input.InputFolder = Input;
        settings.Output.OutputFolder = Output;
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return Path.Combine(result.ReportFolder, ReportWriter.ReportFileName);
    }

    [Fact]
    public async Task Run_WritesNamesThatStartLikeAFormulaAsPlainText()
    {
        string report = File.ReadAllText(await RunAsync());

        Assert.Contains("\"'=1+1", report);
        Assert.DoesNotContain("\"=1+1", report);
        Assert.Contains("\"'-Intro-.gp\"", report);
        Assert.Contains("\"'=1.gp\"", report);
        Assert.Contains("\"'a.gp\"", report);
    }

    private static string RemoveFile(string path)
    {
        File.Delete(path);
        return "";
    }

    private static string RemoveFiles(IReadOnlyList<string> paths)
    {
        foreach (string path in paths)
        {
            File.Delete(path);
        }

        return "";
    }

    private string[] ResultFiles() =>
        [.. Directory.GetFiles(Output, "*.gp", SearchOption.AllDirectories).Where(path => !path.Contains(ReportWriter.ReportsFolderName))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeleteResults_WithoutTheListOfWrittenFiles_TakesAllPartsOfSuchSongs(bool isReportOfAnOlderVersion)
    {
        string report = await RunAsync();
        File.Delete(Path.Combine(Path.GetDirectoryName(report)!, ReportWriter.WrittenFilesName));
        if (isReportOfAnOlderVersion)
        {
            // Version 2.10.0 put no apostrophe in front of these names.
            File.WriteAllText(report, File.ReadAllText(report).Replace("\"'=", "\"=").Replace("\"'-", "\"-"));
        }

        var saved = SavedResults.Read(Output);
        var songs = ResultFiles().Select(saved.SongOf).Distinct().Order(StringComparer.Ordinal).ToList();
        OutputCleaner.Clean(OutputCleaner.Plan(Output, Input), RemoveFiles, RemoveFile);

        Assert.Equal(Songs, songs);
        Assert.Empty(ResultFiles());
    }
}
