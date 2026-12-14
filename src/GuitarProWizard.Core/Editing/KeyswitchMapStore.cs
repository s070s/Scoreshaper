using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The keyswitch maps the person saved under a name (<see cref="KeyswitchMap"/>), kept as keyswitch-maps.json next to settings.json:
/// <c>{"version":1,"maps":{"Guitar library":{"map":"Palm mute=C1, Staccato=D1","lead":11}}}</c>. It is a file of its own so that settings.json and every
/// older version reading it stay as they are. A file that cannot be read means no saved maps (a map that does not parse is left out); one that cannot be
/// written keeps the maps for this run only.
/// </summary>
public sealed class KeyswitchMapStore
{
    private const string FileName = "keyswitch-maps.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private readonly string folder;
    private readonly SortedDictionary<string, KeyswitchMap> maps;

    public KeyswitchMapStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        maps = new SortedDictionary<string, KeyswitchMap>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. maps.Keys];

    /// <summary>The map saved under the name (any letter case), or null.</summary>
    public KeyswitchMap? Find(string name) => maps.GetValueOrDefault(name.Trim());

    /// <summary>Saves the map under the name, replacing a map of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, KeyswitchMap map)
    {
        string problem = CheckName(name);
        if (problem.Length > 0)
        {
            return problem;
        }

        maps[name.Trim()] = map;
        Write();
        return "";
    }

    /// <summary>Gives a saved map another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName)
    {
        if (Find(name) is not { } map)
        {
            return $"There is no saved map called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && Find(newName) is not null && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A map called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        maps.Remove(name.Trim());
        maps[newName.Trim()] = map;
        Write();
        return "";
    }

    /// <summary>Deletes a saved map. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (!maps.Remove(name.Trim()))
        {
            return $"There is no saved map called {name.Trim()}.";
        }

        Write();
        return "";
    }

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the map a name of 1 to {LongestName} letters.";

    private static Dictionary<string, KeyswitchMap> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            var read = new Dictionary<string, KeyswitchMap>();
            foreach (var (name, entry) in file is { Version: FileVersion, Maps: not null } ? file.Maps : [])
            {
                if (entry is not null && CheckName(name).Length == 0 && KeyswitchMap.TryParse(entry.Map, entry.Lead, out var map, out _))
                {
                    read[name] = map;
                }
            }

            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            var entries = maps.ToDictionary(pair => pair.Key, pair => new Entry { Map = pair.Value.Text, Lead = pair.Value.LeadTicks });
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Maps = entries });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The maps are still kept for this run; the next start finds the file as it was.
            return;
        }
    }

    private sealed class Entry
    {
        [JsonPropertyName("map")]
        public string Map { get; set; } = "";

        [JsonPropertyName("lead")]
        public int Lead { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("maps")]
        public Dictionary<string, Entry>? Maps { get; set; }
    }
}
