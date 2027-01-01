using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The remap tables the person saved under a name (<see cref="Pitch.PitchRemap"/> text), kept as remap-tables.json next to settings.json:
/// <c>{"version":1,"tables":{"Drop D":"E>D, E2>D2"}}</c>. It is a file of its own so that settings.json and every older version reading
/// it stay as they are. A file that cannot be read means no saved tables; every change follows <see cref="KeptFile{TList}"/>.
/// </summary>
public sealed class RemapTableStore
{
    private const string FileName = "remap-tables.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private readonly KeptFile<SortedDictionary<string, string>> file;
    private SortedDictionary<string, string> tables;

    public RemapTableStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoTables);
        tables = file.Read();
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. tables.Keys.Order(Library.ShownText.Order)];

    /// <summary>The rules text saved under the name (any letter case), or null.</summary>
    public string? Find(string name) => tables.GetValueOrDefault(name.Trim());

    /// <summary>Saves the rules under the name, replacing a table of that name. "" or the sentence that says why the name is not good.</summary>
    public string Save(string name, string rules)
    {
        string problem = CheckName(name);
        if (problem.Length > 0)
        {
            return problem;
        }

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = rules;
            return "";
        });
    }

    /// <summary>Gives a table another name; the new name must not belong to another table. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName) => Change(saved => RenameIn(saved, name, newName));

    private static string RenameIn(SortedDictionary<string, string> saved, string name, string newName)
    {
        if (saved.GetValueOrDefault(name.Trim()) is not { } rules)
        {
            return $"There is no saved table called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && saved.ContainsKey(newName.Trim()) && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A table called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved.Remove(name.Trim());
        saved[newName.Trim()] = rules;
        return "";
    }

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the table a name of 1 to {LongestName} letters.";

    private static SortedDictionary<string, string> NoTables() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, string>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json) is not { Version: FileVersion, Tables: not null } file)
        {
            return null;
        }

        var read = NoTables();
        foreach (var (name, rules) in file.Tables.Where(table => table.Value is not null))
        {
            read.AddUnderFreeName(name, rules, LongestName);
        }

        return read;
    }

    /// <summary>Removes the saved table. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => saved.Remove(name.Trim()) ? "" : $"There is no saved table called {name.Trim()}.");

    private string Change(Func<SortedDictionary<string, string>, string> change) => file.Change(change, saved => tables = saved);

    private static string Format(SortedDictionary<string, string> saved) =>
        JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Tables = new Dictionary<string, string>(saved) });

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("tables")]
        public Dictionary<string, string>? Tables { get; set; }
    }
}
