using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A section is a place in the song: every instrument's sheets share the same ones.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SharedSectionTests : IDisposable
{
    private const int BarCount = 24;
    private const string GuitarHeader = "\\track \"Guitar\" ";
    private const string BassHeader = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 ";
    private const string PianoHeader = "\\track \"Piano\" \\instrument 0 \\tuning E4 B3 G3 D3 A2 E2 ";

    private readonly TempFolder temp = new("shared-sections");

    public void Dispose() => temp.Dispose();

    /// <summary>
    /// 24 bars with one long note each, all different; the bars numbered in "rests" (from 1) are silent. Every fourth bar ends with a
    /// double line, so a section is 4 bars long.
    /// </summary>
    private static string Track(string header, params int[] rests) =>
        header + ":1 " + string.Join(" | ", Enumerable.Range(1, BarCount).Select(bar => BarText(bar, rests))) + " |";

    private static string BarText(int bar, int[] rests)
    {
        string doubleLine = bar % 4 == 0 ? "\\db " : "";
        return doubleLine + (rests.Contains(bar) ? "r" : $"{bar - 1}.3");
    }

    private async Task<List<PartReport>> Preview(string preset, params string[] tracks)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + string.Join(" ", tracks));
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        return result.Files.Single().Parts;
    }

    private static List<string> SectionsOf(List<PartReport> parts, string group) =>
        parts.Where(part => part.Group == group).Select(part => $"{part.Section}: {part.OriginalBars}").ToList();

    [Fact]
    public async Task ABassThatStartsLateAndRestsElsewhere_HasTheGuitarsSections()
    {
        var parts = await Preview(
            BuiltInPresets.PrintableSheetsPerInstrumentPresetName, Track(GuitarHeader), Track(BassHeader, 1, 2, 3, 4, 11, 12, 13, 14));

        var guitar = SectionsOf(parts, "Guitars");
        Assert.Equal(guitar.Skip(1), SectionsOf(parts, "Bass"));
    }

    [Fact]
    public async Task AnInstrumentSilentInASection_GetsNoSheetForIt()
    {
        var parts = await Preview(
            BuiltInPresets.PrintableSheetsPerInstrumentPresetName, Track(GuitarHeader), Track(PianoHeader, 5, 6, 7, 8));

        Assert.Equal(
            ["Section A: 1-4", "Section C: 9-12", "Section D: 13-16", "Section E: 17-20", "Section F: 21-24"],
            SectionsOf(parts, "Keys"));
    }

    [Fact]
    public async Task NamedSections_StayAsTheSongNamesThem()
    {
        const string Named = "\\section \"Intro\" :1 0.3 | 1.3 | 2.3 | 3.3 | \\section \"Verse\" :1 4.3 | 5.3 | 6.3 | 7.3 |";

        var parts = await Preview(
            BuiltInPresets.PrintableSheetsPerInstrumentPresetName, GuitarHeader + Named, BassHeader + ":1 8.3 | 9.3 | 10.3 | 11.3 | 12.3 | 13.3 | 14.3 | 15.3 |");

        Assert.Equal(["Intro: 1-4", "Verse: 5-8"], SectionsOf(parts, "Guitars"));
        Assert.Equal(["Intro: 1-4", "Verse: 5-8"], SectionsOf(parts, "Bass"));
    }

    [Fact]
    public async Task OneFileForAllTracks_KeepsItsParts()
    {
        var parts = await Preview(BuiltInPresets.PrintableSheetsPresetName, Track(GuitarHeader), Track(PianoHeader, 5, 6, 7, 8));

        Assert.Equal(
            ["Section A: 1-4", "Section B: 5-8", "Section C: 9-12", "Section D: 13-16", "Section E: 17-20", "Section F: 21-24"],
            SectionsOf(parts, ""));
    }
}
