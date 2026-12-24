using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests;

public class ContractTests
{
    /// <summary>An emptied test file runs no test and fails none, so nothing else would notice it.</summary>
    [Fact]
    public void TestFiles_AreNeverEmpty()
    {
        string tests = RepositoryFile.Path("tests");
        string[] buildFolders = ["bin", "obj"];

        var emptyFiles = Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(tests, path))
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Intersect(buildFolders).Any())
            .Where(path => string.IsNullOrWhiteSpace(File.ReadAllText(Path.Combine(tests, path))));

        Assert.Empty(emptyFiles);
    }

    [Fact]
    public void FromBarFrets_BuildsOneBarPerFret()
    {
        var score = TestSongs.FromBarFrets(0, 2, -1);

        Assert.Equal(3, score.MasterBars.Count);
        var music = MusicReader.Read(score, [0], CompareMode.NotesAndRhythm);
        Assert.Equal(4, music.Tracks[0].Bars[0].Notes.Count);
        Assert.Equal(40, music.Tracks[0].Bars[0].Notes[0].Pitch);
        Assert.Equal(42, music.Tracks[0].Bars[1].Notes[0].Pitch);
        Assert.True(music.IsBarEmpty(2));
    }

    [Fact]
    public void ScoreCopier_ReturnsIndependentCopy()
    {
        var score = TestSongs.FromBarFrets(0, 2);

        var copy = ScoreCopier.DeepCopy(score);

        Assert.NotSame(score.Tracks[0], copy.Tracks[0]);
        Assert.Equal(2, copy.MasterBars.Count);
    }

    [Fact]
    public void Presets_AllCreate()
    {
        foreach (string name in BuiltInPresets.Names)
        {
            Assert.Equal(name, BuiltInPresets.Create(name).PresetName);
        }

        Assert.Equal(OutputFormat.Midi, BuiltInPresets.Create("Whole song → MIDI").Output.Format);
    }

    [Fact]
    public void SettingsStore_SavesAndLoads()
    {
        using var temp = new TempFolder("store");
        string folder = temp.Path;
        var store = new SettingsStore(folder);
        var settings = BuiltInPresets.Create("Every 8 bars");

        store.SaveLast(settings);
        store.SaveUserPreset("Mine", settings);

        Assert.Equal(8, store.LoadLast().Split.BarsPerPart);
        Assert.True(store.LoadUserPresets().ContainsKey("Mine"));
        Assert.Equal(["presets.json", "settings.json"], Directory.GetFiles(folder).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void SettingsStore_SettingsWithAMissingSectionFallBackToDefaults()
    {
        using var temp = new TempFolder("store");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Tracks\": null }");

        var settings = new SettingsStore(temp.Path).LoadLast();

        Assert.True(settings.HasAllParts());
        Assert.Single(Directory.GetFiles(temp.Path, "settings.damaged-*.json"));
    }

    [Fact]
    public void SettingsStore_KeepsACopyOfADamagedPresetsFile()
    {
        using var temp = new TempFolder("store");
        string folder = temp.Path;
        const string damagedContent = "{ \"Old preset\": { \"PresetName\": ";
        File.WriteAllText(Path.Combine(folder, "presets.json"), damagedContent);
        var store = new SettingsStore(folder);

        store.SaveUserPreset("New", BuiltInPresets.Create("Every 8 bars"));

        Assert.Equal(["New"], store.LoadUserPresets().Keys);
        string copy = Assert.Single(Directory.GetFiles(folder, "presets.damaged-*.json"));
        Assert.Equal(damagedContent, File.ReadAllText(copy));
    }
}
