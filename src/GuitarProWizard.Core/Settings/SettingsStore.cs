using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuitarProWizard.Core.Settings;

/// <summary>Saves last settings and user presets as JSON in %AppData%\GuitarProWizard\.</summary>
public sealed class SettingsStore
{
    private const string LastSettingsFileName = "settings.json";
    private const string PresetsFileName = "presets.json";
    private const string TemporaryEnding = ".saving";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string folder;

    public SettingsStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GuitarProWizard");
    }

    public WizardSettings LoadLast()
    {
        string path = Path.Combine(folder, LastSettingsFileName);
        var settings = ReadJson<WizardSettings>(path, keepDamagedCopy: true);
        if (settings != null && !settings.HasAllParts())
        {
            // A file with a missing section would stop the app at start, so it is treated like a damaged file.
            KeepDamagedCopy(path);
            settings = null;
        }

        return settings ?? new WizardSettings();
    }

    public void SaveLast(WizardSettings settings) => WriteJson(Path.Combine(folder, LastSettingsFileName), settings);

    public Dictionary<string, WizardSettings> LoadUserPresets()
    {
        string path = Path.Combine(folder, PresetsFileName);
        var presets = ReadJson<Dictionary<string, WizardSettings>>(path, keepDamagedCopy: true) ?? [];
        var incomplete = presets.Where(preset => preset.Value == null || !preset.Value.HasAllParts()).Select(preset => preset.Key).ToList();
        if (incomplete.Count > 0)
        {
            KeepDamagedCopy(path);
            incomplete.ForEach(name => presets.Remove(name));
        }

        return presets;
    }

    public void SaveUserPreset(string name, WizardSettings settings)
    {
        var presets = LoadUserPresets();
        var copy = settings.Clone();
        copy.PresetName = name;
        presets[name] = copy;
        WriteJson(Path.Combine(folder, PresetsFileName), presets);
    }

    public static WizardSettings? LoadFile(string path)
    {
        var settings = ReadJson<WizardSettings>(path, keepDamagedCopy: false);
        return settings != null && settings.HasAllParts() ? settings : null;
    }

    private static T? ReadJson<T>(string path, bool keepDamagedCopy) where T : class
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
        }
        catch (JsonException)
        {
            // A damaged settings file falls back to defaults instead of blocking the start.
            if (keepDamagedCopy)
            {
                KeepDamagedCopy(path);
            }

            return null;
        }
    }

    /// <summary>The next save replaces the damaged file, so a dated copy keeps its content for recovery.</summary>
    private static void KeepDamagedCopy(string path)
    {
        string copyName = $"{Path.GetFileNameWithoutExtension(path)}.damaged-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.json";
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

    /// <summary>Writes a temporary file first, then swaps it in, so a crash while saving never leaves a cut-off file.</summary>
    private void WriteJson<T>(string path, T value)
    {
        Directory.CreateDirectory(folder);
        string temporaryPath = path + TemporaryEnding;
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(value, JsonOptions));
        File.Move(temporaryPath, path, overwrite: true);
    }
}
