using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Files saved by a newer program are kept before this one writes over them, and preset names do not differ by capitals alone.</summary>
public sealed class NewerProgramTests : IDisposable
{
    private readonly TempFolder temp = new("newerprogram");

    public void Dispose() => temp.Dispose();

    private string SettingsPath => Path.Combine(temp.Path, "settings.json");

    private string PresetsPath => Path.Combine(temp.Path, "presets.json");

    private int Copies(string name) => Directory.GetFiles(temp.Path, $"{name}.from-newer-version-*.json").Length;

    [Fact]
    public void SettingsOfAHigherProgramVersion_AreCopiedOnce_WithTheUnknownValue()
    {
        File.WriteAllText(SettingsPath, "{ \"AppVersion\": \"99.0.0\", \"SomethingNew\": 1 }");

        new SettingsStore(temp.Path).LoadLast();
        new SettingsStore(temp.Path).LoadLast();

        string copy = Assert.Single(Directory.GetFiles(temp.Path, "settings.from-newer-version-*.json"));
        Assert.Contains("SomethingNew", File.ReadAllText(copy));
    }

    [Theory]
    [InlineData("{ \"AppVersion\": \"1.0.0\" }")]
    [InlineData("{ \"AppVersion\": \"\" }")]
    [InlineData("{ }")]
    public void SettingsOfAnEarlierOrNoVersion_BringNoCopy(string json)
    {
        File.WriteAllText(SettingsPath, json);

        new SettingsStore(temp.Path).LoadLast();

        Assert.Equal(0, Copies("settings"));
    }

    [Fact]
    public void SavedSettings_CarryTheRunningVersion_AndBringNoCopy()
    {
        new SettingsStore(temp.Path).SaveLast(new WizardSettings());

        new SettingsStore(temp.Path).LoadLast();

        string saved = File.ReadAllText(SettingsPath);
        Assert.Contains("\"AppVersion\": \"", saved);
        Assert.DoesNotContain("\"AppVersion\": \"\"", saved);
        Assert.Equal(0, Copies("settings"));
    }

    [Fact]
    public void APresetOfAHigherVersion_GivesOneCopyAndOneNoticeInAll()
    {
        File.WriteAllText(PresetsPath, "{ \"A\": { \"AppVersion\": \"99.0.0\" } }");
        var first = new SettingsStore(temp.Path);

        first.SaveUserPreset("B", new WizardSettings());
        var second = new SettingsStore(temp.Path);
        second.LoadUserPresets();

        Assert.NotEqual("", first.ResetNotice);
        Assert.Equal("", second.ResetNotice);
        Assert.Equal(1, Copies("presets"));
    }

    [Fact]
    public void SavingAPresetInOtherCapitals_ReplacesIt()
    {
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("My riffs", new WizardSettings());

        store.SaveUserPreset("my riffs", new WizardSettings());

        Assert.Equal("my riffs", Assert.Single(store.LoadUserPresets().Keys));
    }

    [Fact]
    public void TwoSavedPresetsThatDifferInCapitals_AreBothKept()
    {
        File.WriteAllText(PresetsPath, "{ \"Riffs\": {}, \"riffs\": {}, \"Other\": {} }");
        var store = new SettingsStore(temp.Path);

        store.SaveUserPreset("riffs", new WizardSettings());

        Assert.Equal(["Other", "Riffs", "riffs"], store.LoadUserPresets().Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Renaming_MayChangeCapitals_ButNotTakeAnotherPresetsName()
    {
        var store = new SettingsStore(temp.Path);
        store.SaveUserPreset("Riffs", new WizardSettings());
        store.SaveUserPreset("Solos", new WizardSettings());

        Assert.False(store.RenameUserPreset("Solos", "RIFFS"));
        Assert.True(store.RenameUserPreset("Riffs", "riffs"));
    }

    [Theory]
    [InlineData("custom")]
    [InlineData("CONVERT ONLY")]
    public void ANewNameThatLooksLikeAReadyOne_IsReserved(string name) => Assert.True(BuiltInPresets.LooksReserved(name));

    [Fact]
    public void TheApp_ComparesPresetNamesWithoutCapitals()
    {
        string code = AppSource.File("ViewModels", "MainViewModel.cs");

        Assert.Contains("PresetNameRules.SavedNameLike(", AppSource.Method(code, "private bool TrySavePreset("));
        Assert.Contains("BuiltInPresets.LooksReserved(", code);
    }
}
