using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A track that a custom tuning cannot fit is worth a look when other tracks were retuned (SS-QB-C03-C04).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class LeftBehindTrackTests : IDisposable
{
    private const string Guitar = "\\track \"Guitar\" \\instrument 25 :4 3.5 0.4 2.4 3.4 |";
    private const string Bass = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 |";

    private readonly TempFolder temp = new("leftbehind");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> RetuneToSixStrings(string tracks)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"S\" . " + tracks)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Pitch.Retune = RetuneTarget.Custom;
        settings.Pitch.CustomTuning = "C2 F2 A#2 D#3 G3 C4";

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: false, null, CancellationToken.None);

        return result.Files.Single();
    }

    [Fact]
    public async Task ABassLeftBehind_WhileTheGuitarWasRetuned_GivesDoneCheck()
    {
        var file = await RetuneToSixStrings(Guitar + " " + Bass);

        Assert.Equal(DoneKind.Check, file.DoneKind);
    }

    [Fact]
    public async Task ASongInWhichNoTrackFits_StaysUnchanged()
    {
        var file = await RetuneToSixStrings(Bass);

        Assert.Equal(DoneKind.Unchanged, file.DoneKind);
    }
}
