using System.Text.Json;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Reset all settings: everything goes back to a first start, but the songs and the folders stay, and no file of the person's own is touched.</summary>
public class SettingsResetTests
{
    private static WizardSettings ChangedSettings()
    {
        var settings = new WizardSettings { PresetName = "Custom", CheckedAddonVersion = "2.0.0", SeenTips = ["editor-rail"] };
        settings.Input.InputFolder = @"C:\Songs";
        settings.Input.IncludeSubfolders = false;
        settings.Input.KeyChoices = [new KeyChoice { File = @"a\b.gp", Key = "G/Em", Stamp = "12-34" }];
        settings.Output.OutputFolder = @"C:\Songs out";
        settings.Output.BackupMinutes = 3;
        settings.Look.Theme = LookTheme.Dark;
        settings.Editor.RecentSongs = [@"C:\Songs\one.gp"];
        settings.Editor.PinnedSongs = [@"C:\Songs\one.gp"];
        settings.Editor.ReopenLastSong = true;
        settings.Editor.VelocityStep = 25;
        settings.Editor.ZoomPercent = 150;
        settings.Editor.KeyOverrides = new Dictionary<string, string> { ["ZoomIn"] = "Ctrl+Alt+Z" };
        return settings;
    }

    private static string Json(WizardSettings settings) => JsonSerializer.Serialize(settings);

    [Fact]
    public void Fresh_PutsEverySettingBack_ButKeepsTheFoldersTheKeyChoicesTheRecentSongsAndTheAddonCheck()
    {
        WizardSettings fresh = SettingsReset.Fresh(ChangedSettings());

        var expected = new WizardSettings { CheckedAddonVersion = "2.0.0" };
        expected.Input.InputFolder = @"C:\Songs";
        expected.Input.KeyChoices = [new KeyChoice { File = @"a\b.gp", Key = "G/Em", Stamp = "12-34" }];
        expected.Output.OutputFolder = @"C:\Songs out";
        expected.Editor.RecentSongs = [@"C:\Songs\one.gp"];
        expected.Editor.PinnedSongs = [@"C:\Songs\one.gp"];
        Assert.Equal(Json(expected), Json(fresh));
        Assert.False(fresh.Editor.ReopenLastSong);
        Assert.Equal(LookTheme.Windows, fresh.Look.Theme);
        Assert.Empty(fresh.Editor.KeyOverrides);
        Assert.Empty(fresh.SeenTips);
    }

    [Fact]
    public void Fresh_ChangesNothingInTheSettingsItWasGiven_AndSharesNoListWithThem()
    {
        WizardSettings current = ChangedSettings();
        string before = Json(current);

        WizardSettings fresh = SettingsReset.Fresh(current);
        fresh.Editor.RecentSongs.Add("changed");
        fresh.Input.KeyChoices[0].Key = "changed";

        Assert.Equal(before, Json(current));
    }

    [Fact]
    public void SavingTheFreshSettings_LeavesEveryOtherFileOfTheSettingsFolderAsItWas()
    {
        using var temp = new TempFolder("reset-settings");
        var store = new SettingsStore(temp.Path);
        store.SaveLast(ChangedSettings());
        store.SaveUserPreset("My preset", ChangedSettings());
        string colours = Path.Combine(temp.Path, "track-colours.json");
        string template = Path.Combine(temp.Path, "templates", "Band.gp");
        Directory.CreateDirectory(Path.GetDirectoryName(template)!);
        File.WriteAllText(colours, "{\"version\":1}");
        File.WriteAllBytes(template, [1, 2, 3]);
        string presetsBefore = File.ReadAllText(Path.Combine(temp.Path, "presets.json"));

        store.SaveLast(SettingsReset.Fresh(store.LoadLast()));

        Assert.Equal("{\"version\":1}", File.ReadAllText(colours));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(template));
        Assert.Equal(presetsBefore, File.ReadAllText(Path.Combine(temp.Path, "presets.json")));
        WizardSettings loaded = store.LoadLast();
        Assert.Equal(@"C:\Songs", loaded.Input.InputFolder);
        Assert.Equal(@"C:\Songs out", loaded.Output.OutputFolder);
        Assert.False(loaded.Editor.ReopenLastSong);
        Assert.Equal(temp.Path, store.Folder);
    }
}
