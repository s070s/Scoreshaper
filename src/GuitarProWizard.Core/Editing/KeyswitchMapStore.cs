using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The keyswitch maps the person saved under a name (<see cref="KeyswitchMap"/>), kept as keyswitch-maps.json next to settings.json:
/// <c>{"version":1,"maps":{"Guitar library":{"map":"Palm mute=C1, Staccato=D1","lead":11}}}</c>. It is a file of its own so that settings.json and every
/// older version reading it stay as they are. A file that cannot be read means no saved maps (a map that does not parse is left out); every change
/// follows <see cref="KeptFile{TList}"/>.
/// </summary>
public sealed class KeyswitchMapStore
{
    private const string FileName = "keyswitch-maps.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private readonly KeptFile<SortedDictionary<string, KeyswitchMap>> file;
    private SortedDictionary<string, KeyswitchMap> maps;

    public KeyswitchMapStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoMaps);
        maps = file.Read();
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. maps.Keys.Order(Library.ShownText.Order)];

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

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = map;
            return "";
        });
    }

    /// <summary>Gives a saved map another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName) => Change(saved => RenameIn(saved, name, newName));

    private static string RenameIn(SortedDictionary<string, KeyswitchMap> saved, string name, string newName)
    {
        if (saved.GetValueOrDefault(name.Trim()) is not { } map)
        {
            return $"There is no saved map called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && saved.ContainsKey(newName.Trim()) && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A map called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved.Remove(name.Trim());
        saved[newName.Trim()] = map;
        return "";
    }

    /// <summary>Deletes a saved map. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => saved.Remove(name.Trim()) ? "" : $"There is no saved map called {name.Trim()}.");

    private string Change(Func<SortedDictionary<string, KeyswitchMap>, string> change) => file.Change(change, saved => maps = saved);

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the map a name of 1 to {LongestName} letters.";

    private static SortedDictionary<string, KeyswitchMap> NoMaps() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, KeyswitchMap>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json) is not { Version: FileVersion, Maps: not null } file)
        {
            return null;
        }

        var read = NoMaps();
        foreach (var (name, entry) in file.Maps)
        {
            if (entry is not null && CheckName(name).Length == 0 && KeyswitchMap.TryParse(entry.Map, entry.Lead, out var map, out _))
            {
                read.AddUnderFreeName(name, map, LongestName);
            }
        }

        return read;
    }

    private static string Format(SortedDictionary<string, KeyswitchMap> saved)
    {
        var entries = saved.ToDictionary(pair => pair.Key, pair => new Entry { Map = pair.Value.Text, Lead = pair.Value.LeadTicks });
        return JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Maps = entries });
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
