using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The list of written files that a run keeps beside report.csv, and what its reader answers from it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SavedResultsTests : IDisposable
{
    private readonly TempFolder temp = new("saved-results");
    private readonly string input;
    private readonly string output;

    public SavedResultsTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
    }

    public void Dispose() => temp.Dispose();

    private string NewFile(string name, string content)
    {
        string path = Path.Combine(output, name);
        File.WriteAllText(path, content);
        return path;
    }

    private string RunFolder(string run) => Path.Combine(output, ReportWriter.ReportsFolderName, run);

    [Fact]
    public async Task Run_ListsEveryWrittenFileWithItsSongSizeSumAndBars()
    {
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |"));
        File.WriteAllBytes(Path.Combine(input, "Scale.gp"), song);
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Sheets.MakeSheets = true;
        settings.Sheets.OnePdfPerSong = true;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        string[] lines = File.ReadAllLines(Path.Combine(result.ReportFolder, ReportWriter.WrittenFilesName));
        var written = lines.Select(line => WrittenFile.FromLine(line)!).OrderBy(line => line.Path, StringComparer.Ordinal).ToList();
        var saved = Directory.GetFiles(output, "*", SearchOption.AllDirectories)
            .Where(path => !path.Contains(ReportWriter.ReportsFolderName)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(saved, written.Select(line => Path.Combine(output, line.Path)));
        Assert.All(written, line => Assert.Equal((input, "Scale.gp"), (line.SongsFolder, line.Song)));
        Assert.All(written, line => Assert.Equal(new FileInfo(Path.Combine(output, line.Path)).Length, line.Size));
        Assert.All(written, line => Assert.Equal(FileSum.OfFile(Path.Combine(output, line.Path))[..16], line.Sum));
        Assert.Contains(written, line => line.Bars == "bars 1-2");
        Assert.Contains(written, line => line.Bars == "" && line.Path.EndsWith("sheets.pdf", StringComparison.Ordinal));
    }

    [Fact]
    public void IsUntouched_WorksWhenTheSecondRunHasAFolderWithAnEarlierName()
    {
        string part = NewFile("a.gp", "first");
        WrittenLines.Add(RunFolder("2026-10-05_12-00-00"), output, part);
        File.WriteAllText(part, "second run");
        WrittenLines.Add(RunFolder("2026-10-01_12-00-00"), output, part);

        Assert.True(SavedResults.Read(output).IsUntouched(part));
    }

    [Fact]
    public void SongOf_AnswersFromTheNewestReport()
    {
        string part = NewFile("a.gp", "x");
        WrittenLines.Add(RunFolder("2026-10-01_12-00-00"), output, part, input, "Old.gp");
        WrittenLines.Add(RunFolder("2026-10-02_12-00-00"), output, part, input, "New.gp");

        var results = SavedResults.Read(output);

        Assert.Equal("New.gp", results.SongOf(part));
        Assert.Equal("", results.SongOf(Path.Combine(output, "b.gp")));
    }

    [Fact]
    public void AListWithACutOffLastLine_IsReadWithoutIt()
    {
        string whole = NewFile("a.gp", "x");
        string half = NewFile("b.gp", "y");
        string folder = RunFolder("2026-10-01_12-00-00");
        WrittenLines.Add(folder, output, whole);
        string list = Path.Combine(folder, ReportWriter.WrittenFilesName);
        WrittenLines.Add(folder, output, half);
        // The power went before the last line's end was written.
        File.WriteAllText(list, File.ReadAllText(list).TrimEnd('\n'));

        var results = SavedResults.Read(output);

        Assert.True(results.IsUntouched(whole));
        Assert.False(results.IsUntouched(half));
    }

    [Fact]
    public void Add_ThatCannotWrite_DoesNotThrow()
    {
        string part = NewFile("a.gp", "x");
        var list = new WrittenList(output, input, () => throw new IOException("The stick is gone."));

        list.Add(part, File.ReadAllBytes(part), "a.gp", "", "a");

        Assert.False(SavedResults.Read(output).IsUntouched(part));
    }
}
