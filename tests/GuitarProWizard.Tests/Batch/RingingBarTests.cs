using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>"Leave out silent parts" and a bar in which a note only rings on.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RingingBarTests
{
    [Theory]
    [InlineData(":1 5.3 | -.3 | -.3 |", 1, 1)]
    [InlineData(":1 5.3 | :2 -.3 7.3 |", 1, 2)]
    [InlineData(":1 5.3 | -.3 | 5.3 |", 1, 2)]
    [InlineData(":1 5.3 | -.3 | -.3 | -.3 | -.3 | -.3 | -.3 | -.3 |", 4, 2)]
    public async Task OnlyASingleBarInWhichNothingBegins_IsLeftOut(string bars, int barsPerPart, int partsWritten)
    {
        using var temp = new TempFolder("ringing");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + bars);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Split.BarsPerPart = barsPerPart;
        settings.Split.LeaveOutSilentParts = true;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        Assert.Equal(partsWritten, result.Files.Single().Parts.Count);
    }
}
