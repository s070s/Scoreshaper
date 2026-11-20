using System.Security.Cryptography;
using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>
/// The Remove setting offers four choices (Off, Repeated bars, Repeated parts, Both). Settings saved by 1.2.1 and older
/// hold five values; each must load and give the same music in the same files as before, except "After split", which has no equal and
/// becomes "Both" (the nearest choice: it leaves out everything After split left out, and the repeats before cutting too).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RemoveChoiceMappingTests : IDisposable
{
    private readonly TempFolder temp = new("remove-mapping");
    private readonly string songs;

    public RemoveChoiceMappingTests()
    {
        // A A B C A B, four bars each, so there are repeated bars and repeated parts for every Remove choice to act on.
        songs = Path.Combine(temp.Path, "songs");
        Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "riff.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(
            0, 2, 3, 5, 0, 2, 3, 5, 7, 8, 10, 12, 1, 4, 6, 9, 0, 2, 3, 5, 7, 8, 10, 12)));
    }

    public void Dispose() => temp.Dispose();

    /// <summary>A settings.json as 1.2.1 saved it: format version 1 and the old Remove value.</summary>
    private static string SavedByVersion121(string removeValue) =>
        "{ \"FormatVersion\": 1, \"PresetName\": \"Custom\", \"Split\": { \"Method\": \"EveryNBars\", \"BarsPerPart\": 4, \"MinimumBarsPerPart\": 1 },"
        + $" \"Match\": {{ \"MinimumPatternBars\": 2, \"MatchAcrossTracks\": true }}, \"Duplicates\": {{ \"Mode\": \"{removeValue}\" }} }}";

    private WizardSettings LoadSavedBy121(string removeValue)
    {
        string settingsFolder = Path.Combine(temp.Path, "settings-" + removeValue);
        Directory.CreateDirectory(settingsFolder);
        File.WriteAllText(Path.Combine(settingsFolder, "settings.json"), SavedByVersion121(removeValue));
        return new SettingsStore(settingsFolder).LoadLast();
    }

    private async Task<Dictionary<string, string>> FilesOfRunAsync(WizardSettings settings, string name)
    {
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out-" + name);
        settings.Output.Format = OutputFormat.GuitarPro;
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        // The music of each written file as text (every note, tempo and bar), not its bytes: a Guitar Pro file holds the time it was written.
        return Directory.GetFiles(settings.Output.OutputFolder, "*.gp", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(settings.Output.OutputFolder, path),
                path => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(SongFacts.FingerprintText(ScoreReader.LoadFile(path))))));
    }

    [Theory]
    [InlineData("Off", DuplicateRemovalMode.Off)]
    [InlineData("InWholeSong", DuplicateRemovalMode.InWholeSong)]
    [InlineData("AfterSplitting", DuplicateRemovalMode.Both)]
    [InlineData("Both", DuplicateRemovalMode.Both)]
    [InlineData("RepeatedParts", DuplicateRemovalMode.RepeatedParts)]
    public void SettingsSavedBy121_LoadWithTheNewRemoveChoice(string savedValue, DuplicateRemovalMode expected)
    {
        var settings = LoadSavedBy121(savedValue);

        Assert.Equal(expected, settings.Duplicates.Mode);
    }

    [Theory]
    [InlineData("Off", DuplicateRemovalMode.Off)]
    [InlineData("InWholeSong", DuplicateRemovalMode.InWholeSong)]
    [InlineData("Both", DuplicateRemovalMode.Both)]
    [InlineData("RepeatedParts", DuplicateRemovalMode.RepeatedParts)]
    public async Task SettingsSavedBy121_GiveTheSameFilesAsTheOldValueDid(string savedValue, DuplicateRemovalMode oldMode)
    {
        var loaded = LoadSavedBy121(savedValue);
        var direct = LoadSavedBy121("Off");
        direct.Duplicates.Mode = oldMode;

        var loadedFiles = await FilesOfRunAsync(loaded, "loaded-" + savedValue);
        var directFiles = await FilesOfRunAsync(direct, "direct-" + savedValue);

        Assert.NotEmpty(loadedFiles);
        Assert.Equal(directFiles, loadedFiles);
    }

    [Fact]
    public async Task AfterSplit_GivesTheFilesOfBoth()
    {
        var loaded = LoadSavedBy121("AfterSplitting");
        var both = LoadSavedBy121("Both");

        var loadedFiles = await FilesOfRunAsync(loaded, "after-split");
        var bothFiles = await FilesOfRunAsync(both, "both");

        Assert.Equal(bothFiles, loadedFiles);
    }

    [Fact]
    public void MatchAcrossTracks_KeepsItsSavedValueAndItsDefault()
    {
        Assert.True(LoadSavedBy121("Both").Match.MatchAcrossTracks);
        Assert.False(new WizardSettings().Match.MatchAcrossTracks);
    }

    [Fact]
    public void SavedPreset_WithAfterSplit_LoadsAsBoth()
    {
        string folder = Path.Combine(temp.Path, "presets");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "presets.json"), "{ \"Mine\": " + SavedByVersion121("AfterSplitting") + " }");

        var presets = new SettingsStore(folder).LoadUserPresets();

        Assert.Equal(DuplicateRemovalMode.Both, presets["Mine"].Duplicates.Mode);
    }

    [Fact]
    public void SettingsSavedNow_KeepTheirChoiceAndAreNotMappedAgain()
    {
        string folder = Path.Combine(temp.Path, "saved-now");
        var store = new SettingsStore(folder);
        var settings = new WizardSettings();
        settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts;

        store.SaveLast(settings);

        Assert.Equal(DuplicateRemovalMode.RepeatedParts, store.LoadLast().Duplicates.Mode);
    }
}
