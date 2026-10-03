using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuitarProWizard.Core.Settings;

/// <summary>Saves last settings and user presets as JSON in %AppData%\GuitarProWizard\.</summary>
public sealed class SettingsStore
{
    private const string LastSettingsFileName = "settings.json";
    private const string PresetsFileName = "presets.json";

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
        return ReadJson<WizardSettings>(path) ?? new WizardSettings();
    }

    public void SaveLast(WizardSettings settings) => WriteJson(Path.Combine(folder, LastSettingsFileName), settings);

    public Dictionary<string, WizardSettings> LoadUserPresets()
    {
        string path = Path.Combine(folder, PresetsFileName);
        return ReadJson<Dictionary<string, WizardSettings>>(path) ?? [];
    }

    public void SaveUserPreset(string name, WizardSettings settings)
    {
        var presets = LoadUserPresets();
        var copy = settings.Clone();
        copy.PresetName = name;
        presets[name] = copy;
        WriteJson(Path.Combine(folder, PresetsFileName), presets);
    }

    public static WizardSettings? LoadFile(string path) => ReadJson<WizardSettings>(path);

    private static T? ReadJson<T>(string path) where T : class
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
            return null;
        }
    }

    private void WriteJson<T>(string path, T value)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions));
    }
}
