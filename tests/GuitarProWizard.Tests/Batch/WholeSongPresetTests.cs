using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The whole-song presets give the whole song: the silent bars at its start and end stay.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class WholeSongPresetTests : IDisposable
{
    private const string CountInSong =
        "\\track \"Guitar\" :1 r | 3.3 | r \\track \"Silent\" :1 r | r | r \\track \"Drums\" \\instrument percussion :1 r | 38 | r";

    private readonly TempFolder temp = new("wholesong");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> Process(WizardSettings settings)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TrackSongs.Build(CountInSong)));
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        var result = await new BatchProcessor().RunAsync(settings, previewOnly: false, null, CancellationToken.None);
        return result.Files.Single();
    }

    [Fact]
    public async Task ConvertOnly_KeepsTheSilentFirstAndLastBar()
    {
        var report = await Process(BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName));

        Assert.Equal(FileStatus.Success, report.Status);
        var part = Assert.Single(report.Parts);
        string guitarPro = part.Outputs.Single(path => path.EndsWith(".gp", StringComparison.Ordinal));
        Assert.Equal(3, ScoreReader.LoadFile(guitarPro).MasterBars.Count);
    }

    [Fact]
    public async Task BackingTrack_KeepsTheSilentFirstAndLastBar()
    {
        var report = await Process(BuiltInPresets.Create("MIDI backing track without drums"));

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Equal("1-3", Assert.Single(report.Parts).OriginalBars);
    }

    [Fact]
    public async Task OneFilePerTrack_ATrackWithoutNotesStillWritesNoFile()
    {
        var report = await Process(BuiltInPresets.Create("Whole songs, one file per track"));

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Empty(report.Parts.Where(part => part.Group == "Silent").SelectMany(part => part.Outputs));
        Assert.NotEmpty(report.Parts.Where(part => part.Group == "Guitar").SelectMany(part => part.Outputs));
    }

    [Theory]
    [InlineData("Whole songs as MIDI files", "Whole songs as MIDI files")]
    [InlineData("Backing track without drums \u2192 MIDI", "MIDI backing track without drums")]
    [InlineData("Songs retuned to Drop D", "Songs retuned to Drop D")]
    public void SettingsSavedUnderAWholeSongPreset_TakeTheNewSwitches(string savedName, string name)
    {
        string json = "{ \"PresetName\": \"" + savedName + "\", \"Split\": { \"Method\": \"WholeSong\", \"LeaveOutEmptyBars\": true } }";
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), json);

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(name, settings.PresetName);
        Assert.False(settings.Split.LeaveOutEmptyBars);
        Assert.True(settings.Split.LeaveOutSilentParts);
    }

    [Fact]
    public void SettingsSavedUnderCustom_KeepTheirSwitch()
    {
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"PresetName\": \"Custom\", \"Split\": { \"LeaveOutEmptyBars\": true } }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.True(settings.Split.LeaveOutEmptyBars);
        Assert.False(settings.Split.LeaveOutSilentParts);
    }
}
