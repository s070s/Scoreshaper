using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>{bpm} in a file name: the tempo of the part, and the main tempo for a whole song.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PartTempoNameTests : IDisposable
{
    // Six bars: bars 1-2 at 74, bars 3-5 at 173, bar 6 at 74 again.
    private const string TwoTempos = "\\title \"T\" \\tempo 74 . :4 0.6 0.6 0.6 0.6 | 1.6 1.6 1.6 1.6 | \\tempo 173 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | "
        + "4.6 4.6 4.6 4.6 | \\tempo 74 5.6 5.6 5.6 5.6 |";

    private readonly TempFolder temp = new("parttempo");
    private readonly string input;
    private readonly string output;

    public PartTempoNameTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private async Task<List<string>> NamesOfParts(string alphaTex, SplitMethod method, int barsPerPart, string speeds = "100")
    {
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.FileNameTemplate = "{bpm} - {part}";
        settings.Output.Format = OutputFormat.GuitarPro;
        settings.Split.Method = method;
        settings.Split.BarsPerPart = barsPerPart;
        settings.Split.MinimumBarsPerPart = 1;
        settings.Duplicates.Mode = DuplicateRemovalMode.Off;
        settings.Practice.Speeds = speeds;

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        return [.. result.Files.Single().Parts.SelectMany(part => part.Outputs).Select(path => Path.GetFileNameWithoutExtension(path))];
    }

    [Fact]
    public async Task EachPart_IsNamedByItsOwnTempo_TheOneThatSoundsLongest()
    {
        var names = await NamesOfParts(TwoTempos, SplitMethod.EveryNBars, 2);

        // Part 3 holds one bar at 173 and one at 74: the slower bar sounds longer.
        Assert.Equal(["74 - 1", "173 - 2", "74 - 3"], names);
    }

    [Fact]
    public async Task AWholeSong_KeepsItsMainTempo()
    {
        var names = await NamesOfParts(TwoTempos, SplitMethod.WholeSong, 2);

        Assert.StartsWith("74 - ", Assert.Single(names));
    }

    [Fact]
    public async Task EveryPracticeSpeedOfAPart_HasTheSameNumber()
    {
        var names = await NamesOfParts(TwoTempos, SplitMethod.EveryNBars, 2, "70, 100");

        Assert.Equal(6, names.Count);
        Assert.Equal(2, names.Count(name => name.StartsWith("173 - 2", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(74, 148, 148, 74)]
    [InlineData(148, 148, 74, 148)]
    public void ATie_GivesTheTempoThatComesFirst(int first, int second, int third, int expected)
    {
        var score = TestSongs.FromAlphaTex($"\\tempo {first} . :4 0.6 0.6 0.6 0.6 | \\tempo {second} 1.6 1.6 1.6 1.6 | \\tempo {third} 2.6 2.6 2.6 2.6 |");

        Assert.Equal(expected, SongFacts.Read(score).TempoOfBars([0, 1, 2]));
    }
}
