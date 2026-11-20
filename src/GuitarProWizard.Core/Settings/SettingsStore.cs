using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Settings;

/// <summary>Saves last settings and user presets as JSON in %AppData%\ScoreShaper\.</summary>
public sealed class SettingsStore
{
    private const string LastSettingsFileName = "settings.json";
    private const string PresetsFileName = "presets.json";
    private const string DamagedCopyLabel = "damaged";
    private const string NewerVersionCopyLabel = "from-newer-version";
    private const string SavedCopyLabel = "saved";

    // Settings sections hold single values and lists, so two levels (file, section) reach every setting.
    private const int SalvageDepth = 2;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Hand-edited files often have comments or a comma too many; both are harmless.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string folder;

    public SettingsStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
    }

    public WizardSettings LoadLast()
    {
        string path = Path.Combine(folder, LastSettingsFileName);
        string? json = ReadText(path);
        if (json == null)
        {
            return new WizardSettings();
        }

        WizardSettings? settings = ReadSettings(json, path, keepCopies: true);
        if (settings == null || !settings.HasAllParts())
        {
            // A file with a missing section would stop the app at start, so it is treated like a damaged file.
            KeepCopy(path, DamagedCopyLabel);
            return new WizardSettings();
        }

        return settings;
    }

    public void SaveLast(WizardSettings settings) => WriteJson(Path.Combine(folder, LastSettingsFileName), Stamped(settings));

    public Dictionary<string, WizardSettings> LoadUserPresets()
    {
        string path = Path.Combine(folder, PresetsFileName);
        string? json = ReadText(path);
        if (json == null)
        {
            return [];
        }

        JsonObject? root = ParseObject(json);
        if (root == null)
        {
            KeepCopy(path, DamagedCopyLabel);
            return [];
        }

        // Each preset is read on its own, so one preset that cannot be read does not lose the others.
        var presets = new Dictionary<string, WizardSettings>();
        foreach (var (name, presetJson) in root)
        {
            WizardSettings? preset = presetJson == null ? null : ReadSettings(presetJson.ToJsonString(), path, keepCopies: true);
            if (preset != null && preset.HasAllParts())
            {
                // A name a built-in preset has now (renamed in 1.2.2 or new) would hide the saved one: keep it under another name.
                string keptName = BuiltInPresets.IsReservedName(name) ? FreeSavedName(name, root, presets) : name;
                preset.PresetName = keptName;
                presets[keptName] = preset;
                continue;
            }

            // Several bad presets make one copy: a second copy from the same second is not made.
            KeepCopy(path, DamagedCopyLabel);
        }

        return presets;
    }

    /// <summary>"name (saved)", numbered ("name (saved) 2") when that is taken by another saved preset.</summary>
    private static string FreeSavedName(string name, JsonObject root, Dictionary<string, WizardSettings> presets)
    {
        string candidate = $"{name} ({SavedCopyLabel})";
        for (int number = 2; root.ContainsKey(candidate) || presets.ContainsKey(candidate); number++)
        {
            candidate = $"{name} ({SavedCopyLabel}) {number}";
        }

        return candidate;
    }

    public void SaveUserPreset(string name, WizardSettings settings)
    {
        var presets = LoadUserPresets();
        var copy = Stamped(settings);
        copy.PresetName = name;
        presets[name] = copy;
        WriteJson(Path.Combine(folder, PresetsFileName), presets);
    }

    /// <summary>Gives a saved preset another name. False when there is no preset with the old name or the new name is already taken.</summary>
    public bool RenameUserPreset(string oldName, string newName)
    {
        var presets = LoadUserPresets();
        if (presets.ContainsKey(newName) || !presets.Remove(oldName, out WizardSettings? preset))
        {
            return false;
        }

        preset.PresetName = newName;
        presets[newName] = preset;
        WriteJson(Path.Combine(folder, PresetsFileName), presets);
        return true;
    }

    /// <summary>Removes a saved preset. False when there is no preset with that name.</summary>
    public bool DeleteUserPreset(string name)
    {
        var presets = LoadUserPresets();
        if (!presets.Remove(name))
        {
            return false;
        }

        WriteJson(Path.Combine(folder, PresetsFileName), presets);
        return true;
    }

    /// <summary>A settings file given to the command line tool; never changed or copied.</summary>
    public static WizardSettings? LoadFile(string path)
    {
        string? json = ReadText(path);
        WizardSettings? settings = json == null ? null : ReadSettings(json, path, keepCopies: false);
        return settings != null && settings.HasAllParts() ? settings : null;
    }

    /// <summary>
    /// Reads settings from any app version. Values this version cannot read (a choice added by a newer version, or a
    /// hand-edited mistake) keep their defaults, and everything else is kept; the original file is kept as a copy.
    /// </summary>
    private static WizardSettings? ReadSettings(string json, string path, bool keepCopies)
    {
        WizardSettings? settings = TryDeserialize<WizardSettings>(json);
        if (settings == null)
        {
            JsonObject? root = ParseObject(json);
            if (root == null)
            {
                return null;
            }

            settings = new WizardSettings();
            SalvageInto(settings, root, SalvageDepth);
            if (keepCopies)
            {
                KeepCopy(path, DamagedCopyLabel);
            }
        }

        if (settings.FormatVersion > WizardSettings.CurrentFormatVersion && keepCopies)
        {
            // The next save writes this version's format, so the newer file is kept for when the newer app is back.
            KeepCopy(path, NewerVersionCopyLabel);
        }

        return Upgrade(settings);
    }

    /// <summary>
    /// Brings settings saved by an older version to the current format. The 1.2.2 preset renames are handled here by
    /// name (no saved value changed its meaning); when a value does get a new meaning, raise
    /// WizardSettings.CurrentFormatVersion and add a step here, e.g. "if (settings.FormatVersion &lt; 3) { ... }".
    /// Format 2 (1.2.2): Remove has four choices, so the saved "After split" becomes "Both".
    /// </summary>
    private static WizardSettings Upgrade(WizardSettings settings)
    {
        // Hand-edited files can lack the section; the file check after reading handles that.
        if (settings.FormatVersion < 2 && settings.Duplicates is { Mode: DuplicateRemovalMode.AfterSplitting })
        {
            settings.Duplicates.Mode = DuplicateRemovalMode.Both;
        }

        // A preset renamed in 1.2.2: the saved values are kept, only the name shown in the list is the new one.
        // A hand-edited file may have no name at all; the file check after reading handles that.
        if (settings.PresetName is not { } presetName)
        {
            return settings;
        }

        if (BuiltInPresets.KeepsOldSettings(presetName))
        {
            // The saved values differ from the merged preset, and values that differ from a preset show as Custom.
            settings.PresetName = BuiltInPresets.CustomPresetName;
        }
        else if (BuiltInPresets.RenamedTo(presetName) is { } newName)
        {
            settings.PresetName = newName;
        }

        return settings;
    }

    /// <summary>Copies every value that can be read into the object, one property at a time; the others keep their defaults.</summary>
    private static void SalvageInto(object target, JsonObject json, int depth)
    {
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || !json.TryGetPropertyValue(property.Name, out JsonNode? node) || node == null)
            {
                continue;
            }

            object? value = TryDeserialize(node, property.PropertyType);
            if (value != null)
            {
                property.SetValue(target, value);
                continue;
            }

            // A whole section could not be read: read its values one by one into the section's defaults.
            object? section = property.GetValue(target);
            if (depth > 1 && section != null && node is JsonObject sectionJson)
            {
                SalvageInto(section, sectionJson, depth - 1);
            }
        }
    }

    private static WizardSettings Stamped(WizardSettings settings)
    {
        var copy = settings.Clone();
        copy.FormatVersion = WizardSettings.CurrentFormatVersion;
        return copy;
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A locked or unreadable file falls back to defaults instead of blocking the start.
            return null;
        }
    }

    private static T? TryDeserialize<T>(string json) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static object? TryDeserialize(JsonNode node, Type type)
    {
        try
        {
            return node.Deserialize(type, JsonOptions);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static JsonObject? ParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The next save replaces the file, so a dated copy keeps its content for recovery.</summary>
    private static void KeepCopy(string path, string label)
    {
        string copyName = $"{Path.GetFileNameWithoutExtension(path)}.{label}-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json";
        string copyPath = Path.Combine(Path.GetDirectoryName(path)!, copyName);
        try
        {
            File.Copy(path, copyPath, overwrite: false);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Loading must still work; a copy from the same second may already exist.
        }
    }

    private void WriteJson<T>(string path, T value)
    {
        Directory.CreateDirectory(folder);
        SafeFile.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions), new UTF8Encoding(false));
    }
}
