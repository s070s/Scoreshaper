using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Print and Export as they run behind the progress window (R1-C18-010, R7-H17-002): progress lines, Cancel, and one write of the song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class EditorMakingTests : IDisposable
{
    private const string Band = "\\title \"Band\" . \\track \"Guitar\" :4 5.6 6.6 7.6 8.6 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 |";

    private readonly TempFolder folder = new("making");

    public EditorMakingTests() => SongParts.Store = new PartStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static Score Song() => TestSongs.FromAlphaTex(Band);

    private static List<SongPart?> ThreeParts(Score score)
    {
        Assert.Equal("", SongParts.Add(score, "First", out var first));
        Assert.Equal("", SongParts.SetTrack(first!, score.Tracks[0], false));
        Assert.Equal("", SongParts.Add(score, "Second", out var second));
        Assert.Equal("", SongParts.SetTrack(second!, score.Tracks[1], false));
        return [null, first, second];
    }

    private string NewFolder(string name) => Directory.CreateDirectory(Path.Combine(folder.Path, name)).FullName;

    private static SongSaver Saver() => new(path => { File.Delete(path); return ""; }, _ => true, null, false);

    private static ExportResult Export(Score score, ExportFormat format, string output, IReadOnlyList<SongPart?> parts,
        Action<string>? show = null, Func<Score, byte[]>? writeSong = null, CancellationToken cancel = default) =>
        EditorExport.Run(score, [], new ExportRequest(format, output, "Band", parts), new SheetSettings(), Saver(), null, show, writeSong, cancel);

    [Fact]
    public void Print_TellsEachPage_AndACancelledJobGivesNoPages()
    {
        var score = Song();
        var request = new PrintRequest(ThreeParts(score));
        var lines = new List<string>();
        using var stop = new CancellationTokenSource();

        var whole = EditorPrint.Make(score, [], request, new SheetSettings(), isDemo: false, lines.Add);
        var stopped = EditorPrint.Make(score, [], request, new SheetSettings(), isDemo: false, _ => stop.Cancel(), stop.Token);

        Assert.Equal(Enumerable.Range(1, whole.Pages.Count).Select(page => $"Making page {page} of {whole.Pages.Count}"), lines);
        Assert.False(whole.WasStopped);
        Assert.True(stopped.WasStopped);
        Assert.Empty(stopped.Pages);
    }

    [Theory]
    [InlineData(ExportFormat.GuitarPro)]
    [InlineData(ExportFormat.Midi)]
    [InlineData(ExportFormat.Pdf)]
    [InlineData(ExportFormat.Png)]
    public void Export_CancelledAtTheSecondStep_LeavesNoFile(ExportFormat format)
    {
        var score = Song();
        string output = NewFolder("out");
        using var stop = new CancellationTokenSource();
        int steps = 0;

        var result = Export(score, format, output, ThreeParts(score), _ =>
        {
            if (++steps == 2)
            {
                stop.Cancel();
            }
        }, cancel: stop.Token);

        Assert.True(result.WasStopped);
        Assert.Empty(result.Files);
        Assert.Empty(Directory.GetFiles(output));
    }

    [Fact]
    public void WriteAll_AfterCancel_LeavesNoFile()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        string path = Path.Combine(folder.Path, "one.pdf");

        var result = EditorExport.WriteAll([(path, [1])], folder.Path, "PDF", stop.Token);

        Assert.True(result.WasStopped);
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(ExportFormat.GuitarPro)]
    [InlineData(ExportFormat.Png)]
    public void Export_OfThreeParts_WritesTheWholeSongOnce_AndGivesTheSameFilesAsOnePartAtATime(ExportFormat format)
    {
        var score = Song();
        var parts = ThreeParts(score);
        int writes = 0;

        var together = Export(score, format, NewFolder("together"), parts, writeSong: song =>
        {
            writes++;
            return GuitarProWriter.ToBytes(song);
        });
        var alone = parts.SelectMany((part, index) => Export(score, format, NewFolder($"alone {index}"), [part]).Files).ToList();

        Assert.Equal("", together.Problem);
        Assert.Equal(1, writes);
        Assert.Equal(alone.Select(Path.GetFileName), together.Files.Select(Path.GetFileName));
        foreach (var (single, joint) in alone.Zip(together.Files))
        {
            if (format == ExportFormat.Png)
            {
                Assert.Equal(File.ReadAllBytes(single), File.ReadAllBytes(joint));
                continue;
            }

            Assert.Equal(EditTestHelper.SavedContent(ScoreReader.LoadFile(single)), EditTestHelper.SavedContent(ScoreReader.LoadFile(joint)));
        }
    }

    [Fact]
    public void TheEditor_DrawsNothingAndMakesNoBackupWhileFilesAreMade()
    {
        // Drawing changes the song for a moment without waiting for a reader, so a file made meanwhile could miss a tie.
        Assert.Contains("if (isMakingFiles)", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void ShowFrame("));
        Assert.Contains("|| isMakingFiles ||", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.Backups.cs"), "private void OnBackupTick("));
        Assert.Contains("WithTheSongAtRest(() => Dialogs.RunWithProgress(", AppSource.File("ViewModels", "EditorViewModel.Print.cs"));
        Assert.Contains("WithTheSongAtRest(() => Dialogs.AskExport(", AppSource.File("ViewModels", "EditorViewModel.Export.cs"));
    }
}
