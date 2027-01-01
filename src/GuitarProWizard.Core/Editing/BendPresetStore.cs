using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bend and vibrato presets the person saved under a name (<see cref="BendSettings"/>), kept as bend-presets.json next to settings.json:
/// <c>{"version":1,"presets":{"Slow vibrato":{"Direction":"Both","DepthCents":50,...}}}</c>. It is a file of its own so that settings.json and every
/// older version reading it stay as they are. A file that cannot be read means no presets (a preset with a value out of range is left out);
/// every change follows <see cref="KeptFile{TList}"/>. A preset is applied again with other settings by changing the settings that
/// <see cref="Find"/> gives (<c>preset with { DepthCents = 200 }</c>).
/// </summary>
public sealed class BendPresetStore
{
    private const string FileName = "bend-presets.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private static readonly JsonSerializerOptions JsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly KeptFile<SortedDictionary<string, BendSettings>> file;
    private SortedDictionary<string, BendSettings> presets;

    public BendPresetStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoPresets);
        presets = file.Read();
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. presets.Keys.Order(Library.ShownText.Order)];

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

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = settings;
            return "";
        });
    }

    /// <summary>Gives a preset another name; the new name must not belong to another preset. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName) => Change(saved => RenameIn(saved, name, newName));

    /// <summary>Why <see cref="Rename"/> would refuse, tried on a copy of the list; nothing is saved.</summary>
    public string RenameProblem(string name, string newName) => RenameIn(new(presets, StringComparer.OrdinalIgnoreCase), name, newName);

    private static string RenameIn(SortedDictionary<string, BendSettings> saved, string name, string newName)
    {
        if (saved.GetValueOrDefault(name.Trim()) is not { } settings)
        {
            return $"There is no saved preset called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && saved.ContainsKey(newName.Trim()) && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A preset called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved.Remove(name.Trim());
        saved[newName.Trim()] = settings;
        return "";
    }

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the preset a name of 1 to {LongestName} letters.";

    private static SortedDictionary<string, BendSettings> NoPresets() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, BendSettings>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json, JsonOptions) is not { Version: FileVersion, Presets: not null } file)
        {
            return null;
        }

        var read = NoPresets();
        foreach (var (name, settings) in file.Presets.Where(entry => entry.Value is not null && entry.Value.Problem().Length == 0))
        {
            read.AddUnderFreeName(name, settings, LongestName);
        }

        return read;
    }

    /// <summary>Removes the saved preset. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => saved.Remove(name.Trim()) ? "" : $"There is no saved preset called {name.Trim()}.");

    private string Change(Func<SortedDictionary<string, BendSettings>, string> change) => file.Change(change, saved => presets = saved);

    private static string Format(SortedDictionary<string, BendSettings> saved) =>
        JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Presets = new Dictionary<string, BendSettings>(saved) }, JsonOptions);

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("presets")]
        public Dictionary<string, BendSettings>? Presets { get; set; }
    }
}
