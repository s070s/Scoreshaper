namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Reset all settings (the Settings page): every setting goes back to what a first start has. What belongs to the person's songs stays: the songs
/// folder and the save folder, the key chosen for each song, the Editor's recent and pinned songs, and the add-on check. This makes settings.json
/// only; the App also clears the last values of the tool windows (tool-settings.json). The saved presets, patterns, tunings, bends, tables, kits,
/// maps, track colours, templates and backups are files of their own and are never touched.
/// </summary>
public static class SettingsReset
{
    /// <summary>The settings after a reset: new ones, with the songs and folders of <paramref name="current"/> put in. <paramref name="current"/> itself is not changed.</summary>
    public static WizardSettings Fresh(WizardSettings current)
    {
        var fresh = new WizardSettings();
        fresh.Input.InputFolder = current.Input.InputFolder;
        fresh.Input.KeyChoices = [.. current.Input.KeyChoices.Select(choice => new KeyChoice { File = choice.File, Key = choice.Key, Stamp = choice.Stamp })];
        fresh.Output.OutputFolder = current.Output.OutputFolder;
        fresh.Editor.RecentSongs = [.. current.Editor.RecentSongs];
        fresh.Editor.RecentTimeSignatures = [.. current.Editor.RecentTimeSignatures];
        fresh.Editor.PinnedSongs = [.. current.Editor.PinnedSongs];
        fresh.CheckedAddonVersion = current.CheckedAddonVersion;
        return fresh;
    }
}
