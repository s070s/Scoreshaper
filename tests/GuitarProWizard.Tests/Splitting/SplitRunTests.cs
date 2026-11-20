using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>Whole runs of the split methods: file names, the bars column and that no bar is lost or doubled.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SplitRunTests : IDisposable
{
    private const string FullBar = ":4 3.5 0.4 2.4 3.4 |";

    private readonly TempFolder temp = new("split-run");
    private readonly string input;
    private readonly string output;

    public SplitRunTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void AddSong(string alphaTex) =>
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));

    private WizardSettings EveryFourBars()
    {
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings) =>
        new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, null);

    private static int CountBars(IEnumerable<string> paths) => paths.Sum(path => ScoreReader.LoadFile(path).MasterBars.Count);

    private static int CountNotes(IEnumerable<string> paths) => paths
        .Select(path => ScoreReader.LoadFile(path).Tracks[0])
        .Sum(track => TrackSongs.Notes(track).Count());

    [Fact]
    public async Task EveryFourBars_WithoutMarkers_NamesPartsByNumber_AndKeepsEveryBarAndNote()
    {
        AddSong("\\track \"G\" " + string.Concat(Enumerable.Repeat(FullBar, 16)));

        var file = (await Run(EveryFourBars())).Files.Single();

        var paths = file.Parts.SelectMany(part => part.Outputs).ToList();
        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Equal(["Part 01", "Part 02", "Part 03", "Part 04"], paths.Select(path => Path.GetFileNameWithoutExtension(path).Split(" - ")[^1]));
        Assert.Equal(16, CountBars(paths));
        Assert.Equal(16 * 4, CountNotes(paths));
    }

    [Fact]
    public async Task EveryFourBars_ShortFirstBar_ShowsPickupAndKeepsEveryBarAndNote()
    {
        AddSong("\\track \"G\" \\ts 1 4 :4 3.5 | \\ts 4 4 " + string.Concat(Enumerable.Repeat(FullBar, 8)));

        var file = (await Run(EveryFourBars())).Files.Single();

        var paths = file.Parts.SelectMany(part => part.Outputs).ToList();
        Assert.Equal(["1-5 (pickup + 4)", "6-9"], file.Parts.Select(part => part.OriginalBars));
        Assert.Equal(9, CountBars(paths));
        Assert.Equal(1 + 8 * 4, CountNotes(paths));
    }

    [Fact]
    public async Task ByRepeats_WithoutRepeatSigns_ShowsTheNoteOnTheSong()
    {
        AddSong("\\track \"G\" " + string.Concat(Enumerable.Repeat(FullBar, 8)));
        var settings = BuiltInPresets.Create("By repeats");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;

        var file = (await Run(settings)).Files.Single();

        Assert.Contains("No repeat signs found: the song stays in one part.", file.Warnings);
    }
}
