using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A track change that fails names the bar of the song, not the bar of the part or of the written-out repeats.</summary>
public sealed class FailedBarNumberTests : IDisposable
{
    private readonly TempFolder temp = new("failed-bar-number");

    public void Dispose() => temp.Dispose();

    /// <summary>Five guitars that only play in bar 11, each another fret of the same string.</summary>
    private static string Track(int fret)
    {
        var bars = Enumerable.Range(1, 16).Select(bar => bar == 11 ? $":4 {fret}.6 {fret}.6 {fret}.6 {fret}.6" : ":1 r");
        return $"\\track \"Guitar {fret}\" " + string.Join(" | ", bars) + " |";
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMergeThatFailsInAPart_NamesTheSongsBar(bool previewOnly)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        var song = TrackSongs.Build([.. Enumerable.Range(1, 5).Select(Track)]);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Tracks.Operations.Add(new TrackOperationSettings { Kind = TrackOperationKind.Merge, Rule = "All", When = OperationTiming.AfterSplit });

        var file = (await new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None)).Files.Single();

        var said = file.Parts.SelectMany(part => part.Warnings.Prepend(part.Reason)).Concat(file.Warnings).Prepend(file.Reason);
        Assert.Contains("bar 11 would need", string.Join("\n", said));
    }
}
