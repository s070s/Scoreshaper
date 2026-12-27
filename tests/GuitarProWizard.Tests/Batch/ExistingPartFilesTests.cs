using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A second run into the same save folder: a part whose music files were there already can still be played.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ExistingPartFilesTests : IDisposable
{
    private const string Song = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 | "
        + "5.5 2.4 4.4 5.4 | 2.3 4.3 2.2 3.2 | 7.5 4.4 6.4 7.4 | 4.3 6.3 4.2 5.2 |";

    private readonly TempFolder temp = new("existing-part-files");
    private readonly string input;
    private readonly string output;

    public ExistingPartFilesTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "Scale.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(Song)));
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(int barsPerPart, OutputFormat format, bool makeSheets)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        settings.Output.Format = format;
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = barsPerPart;
        settings.Sheets.MakeSheets = makeSheets;
        return settings;
    }

    private static async Task<List<PartReport>> Parts(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return result.Files.Single().Parts;
    }

    [Theory]
    [InlineData(OutputFormat.GuitarPro, ".gp")]
    [InlineData(OutputFormat.GuitarProAndMidi, ".mid")]
    public async Task SheetsAddedToASongAlreadyMade_ThePartStillPlaysTheOldFile(OutputFormat format, string ending)
    {
        await Parts(Settings(4, format, makeSheets: false));

        var parts = await Parts(Settings(4, format, makeSheets: true));

        Assert.All(parts, part =>
        {
            var files = PartPlayback.FilesOf(part);
            Assert.Equal(FileStatus.Success, part.Status);
            Assert.Equal("", PartPlayback.WhyNotPlayable(part.Status, files));
            Assert.Equal(ending, Path.GetExtension(PartPlayback.ChooseFile(files)));
        });
    }

    [Fact]
    public async Task APartWhoseFilesAllExisted_StaysSkippedAndNotPlayable()
    {
        await Parts(Settings(4, OutputFormat.GuitarPro, makeSheets: false));

        var parts = await Parts(Settings(4, OutputFormat.GuitarPro, makeSheets: false));

        Assert.All(parts, part =>
        {
            Assert.Equal(FileStatus.Skipped, part.Status);
            Assert.NotEqual("", PartPlayback.WhyNotPlayable(part.Status, PartPlayback.FilesOf(part)));
        });
    }

    [Fact]
    public async Task AnOldFileWithOtherBars_IsNotHandedToTheRow()
    {
        await Parts(Settings(4, OutputFormat.GuitarPro, makeSheets: false));

        var parts = await Parts(Settings(2, OutputFormat.GuitarPro, makeSheets: true));

        // Parts 1 and 2 find the old files of the four-bar parts under their names.
        Assert.All(parts.Take(2), part => Assert.NotEqual("", PartPlayback.WhyNotPlayable(part.Status, PartPlayback.FilesOf(part))));
    }
}
