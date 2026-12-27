using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Building;

/// <summary>A practice speed never goes below the slowest tempo a MIDI file can hold.</summary>
public sealed class LowTempoTests : IDisposable
{
    private readonly TempFolder temp = new("low-tempo");

    public void Dispose() => temp.Dispose();

    [Theory]
    [InlineData(35, 10, 3.58)]
    [InlineData(7, 50, 3.58)]
    [InlineData(120, 50, 60)]
    [InlineData(90, 70, 63)]
    public void AScaledTempo_StaysWritable(double tempo, int percent, double expected) => Assert.Equal(expected, TempoScaler.Scaled(tempo, percent));

    [Theory]
    [InlineData(35, true)]
    [InlineData(120, false)]
    public void ARun_SaysWhenTheTempoIsHeldAtTheLimit(int tempo, bool isSaid)
    {
        string path = Path.Combine(temp.Path, "song.gp");
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\tempo {tempo} . :4 0.6 0.6 0.6 0.6 |")));
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = temp.Path;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Practice.Speeds = "10";

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "song.gp", _ => { }, CancellationToken.None);

        var warnings = report.Parts.SelectMany(part => part.Warnings).Concat(report.Warnings);
        Assert.Equal(isSaid, warnings.Any(warning => warning.Contains("so it is 3.58.", StringComparison.Ordinal)));
    }
}
