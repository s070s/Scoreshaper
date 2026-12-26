using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Whole runs: notes that only tell what a cut did give no "check".</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RepeatNoteRunTests : IDisposable
{
    private const string EightBarRepeat = "\\ro :1 0.6 | 1.6 | 2.6 | 3.6 | 4.6 | 5.6 | 6.6 | \\rc 2 7.6 |";
    private const string UnclosedStart = "\\ro :1 0.6 | 1.6 |";
    private const string SoundNote = "\"Bass Guitar\" has a guitar sound, so it counts by its sound, not by its name.";

    private readonly TempFolder temp = new("repeat-notes");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> RunSong(string alphaTex, Action<WizardSettings> change)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
        var settings = BuiltInPresets.Create("Whole songs as Guitar Pro files");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        change(settings);
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return result.Files.Single();
    }

    private static void CutInto(WizardSettings settings, int bars)
    {
        settings.Split.Method = SplitMethod.EveryNBars;
        settings.Split.BarsPerPart = bars;
        settings.Split.MinimumBarsPerPart = 1;
        settings.Split.KeepRepeatBlocksWhole = false;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task CutRepeat_IsPlainDone_WithANoteOnTheFirstAndLastPart(int bars)
    {
        var file = await RunSong(EightBarRepeat, settings => CutInto(settings, bars));

        Assert.Equal(DoneKind.Plain, file.DoneKind);
        Assert.Equal([InformationNote.RepeatCut], file.Parts[0].Warnings);
        Assert.Equal([InformationNote.RepeatCut], file.Parts[^1].Warnings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnclosedRepeatStart_IsPlainDoneWithoutANote(bool isCut)
    {
        var file = await RunSong(UnclosedStart, settings =>
        {
            if (isCut)
            {
                CutInto(settings, 1);
            }
        });

        Assert.Equal(DoneKind.Plain, file.DoneKind);
        Assert.All(file.Parts, part => Assert.Empty(part.Warnings));
    }

    [Fact]
    public async Task SoundNote_OnAWholeSong_IsPlainDoneAndNotUnchanged()
    {
        var file = await RunSong("\\track \"Bass Guitar\" \\instrument 25 :4 0.6 r r r |", _ => { });

        Assert.Equal([SoundNote], file.Warnings);
        Assert.Equal(DoneKind.Plain, file.DoneKind);
        Assert.Equal(DoneKind.Plain, ReportRows.Of(file)[0].DoneKind);
    }

    [Theory]
    [InlineData("Bass, Guitars", OutputFilesMode.AllTogether)]
    [InlineData("All", OutputFilesMode.OnePerFamily)]
    public async Task SoundNote_IsToBeCheckedWhenTheFamilyDecidesWhatIsMade(string keepTracks, OutputFilesMode files)
    {
        var file = await RunSong("\\track \"Bass Guitar\" \\instrument 25 :4 0.6 r r r |", settings =>
        {
            settings.Tracks.KeepTracks = keepTracks;
            settings.Tracks.OutputFiles = files;
        });

        Assert.Equal(DoneKind.Check, file.DoneKind);
    }

    [Fact]
    public void ARealWarningBesideAnInformationNote_IsStillToCheck()
    {
        Assert.Equal(DoneKind.Check, UnchangedNote.KindOf([SoundNote, "A real warning."], somethingChanged: false, partCount: 1));
    }
}
