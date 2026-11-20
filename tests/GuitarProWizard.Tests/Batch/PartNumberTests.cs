using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Part numbers count the files that are written, so a part left out as a repeat leaves no gap.</summary>
public sealed class PartNumberTests : IDisposable
{
    private readonly TempFolder temp = new("part-numbers");

    public void Dispose() => temp.Dispose();

    [Fact]
    public async Task PracticeLoopsEachOnce_NumberOnlyTheWrittenParts_AndKeepTheOriginalBars()
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        // Four loops of 4 bars: A, B, A again (left out), C.
        var frets = new[] { 0, 0, 0, 0, 2, 2, 2, 2, 0, 0, 0, 0, 5, 5, 5, 5 };
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        var settings = BuiltInPresets.Create("Practice loops: 4 bars, each once");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var parts = result.Files.Single().Parts;
        Assert.Equal([1, 2, 0, 3], parts.Select(part => part.PartNumber));
        Assert.Equal("Part 1", parts[2].SameAs);
        Assert.Equal("9-12", parts[2].OriginalBars);
        Assert.Equal("13-16", parts[3].OriginalBars);
        var fileNames = Directory.GetFiles(settings.Output.OutputFolder, "*.gp", SearchOption.AllDirectories).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(3, fileNames.Count);
        Assert.Contains(fileNames, name => name!.Contains("Part 03"));
    }
}
