using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bend and vibrato presets the person saved under a name (<see cref="BendSettings"/>), kept as bend-presets.json next to settings.json:
/// <c>{"version":1,"presets":{"Slow vibrato":{"Direction":"Both","DepthCents":50,...}}}</c>. It is a file of its own so that settings.json and every
/// older version reading it stay as they are. A file that cannot be read means no presets (a preset with a value out of range is left out);
/// one that cannot be written keeps the presets for this run only. A preset is applied again with other settings by changing the settings that
/// <see cref="Find"/> gives (<c>preset with { DepthCents = 200 }</c>).
/// </summary>
public sealed class BendPresetStore
{
    private const string FileName = "bend-presets.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly string folder;
    private readonly SortedDictionary<string, BendSettings> presets;

    public BendPresetStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        presets = new SortedDictionary<string, BendSettings>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. presets.Keys];

    /// <summary>The settings saved under the name (any letter case), or null.</summary>
    public BendSettings? Find(string name) => presets.GetValueOrDefault(name.Trim());

    /// <summary>Saves the settings under the name, replacing a preset of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, BendSettings settings)
    {
        string problem = CheckName(name);
        problem = problem.Length > 0 ? problem : settings.Problem();
        if (problem.Length > 0)
        {
            return problem;
        }

        presets[name.Trim()] = settings;
        Write();
        return "";
    }

    /// <summary>Gives a preset another name; the new name must not belong to another preset. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName)
    {
        if (Find(name) is not { } settings)
        {
            return $"There is no saved preset called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && Find(newName) is not null && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A preset called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        presets.Remove(name.Trim());
        presets[newName.Trim()] = settings;
        Write();
        return "";
    }

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the preset a name of 1 to {LongestName} letters.";

    private static Dictionary<string, BendSettings> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path), JsonOptions) : null;
            return file is { Version: FileVersion, Presets: not null }
                ? file.Presets.Where(entry => entry.Value is not null && entry.Value.Problem().Length == 0).ToDictionary(entry => entry.Key, entry => entry.Value)
                : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Removes the saved preset. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (Find(name) is null)
        {
            return $"There is no saved preset called {name.Trim()}.";
        }

        presets.Remove(name.Trim());
        Write();
        return "";
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Presets = new Dictionary<string, BendSettings>(presets) }, JsonOptions);
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The presets are still kept for this run; the next start finds the file as it was.
            return;
        }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("presets")]
        public Dictionary<string, BendSettings>? Presets { get; set; }
    }
}
