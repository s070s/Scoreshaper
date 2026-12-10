using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The remap tables the person saved under a name (<see cref="Pitch.PitchRemap"/> text), kept as remap-tables.json next to settings.json:
/// <c>{"version":1,"tables":{"Drop D":"E>D, E2>D2"}}</c>. It is a file of its own so that settings.json and every older version reading
/// it stay as they are. A file that cannot be read means no saved tables; one that cannot be written keeps the tables for this run only.
/// </summary>
public sealed class RemapTableStore
{
    private const string FileName = "remap-tables.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private readonly string folder;
    private readonly SortedDictionary<string, string> tables;

    public RemapTableStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        tables = new SortedDictionary<string, string>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. tables.Keys];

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

        tables[name.Trim()] = rules;
        Write();
        return "";
    }

    /// <summary>Gives a table another name; the new name must not belong to another table. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName)
    {
        if (Find(name) is not { } rules)
        {
            return $"There is no saved table called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && Find(newName) is not null && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A table called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        tables.Remove(name.Trim());
        tables[newName.Trim()] = rules;
        Write();
        return "";
    }

    private static string CheckName(string name) =>
        name.Trim().Length is > 0 and <= LongestName ? "" : $"Give the table a name of 1 to {LongestName} letters.";

    private static Dictionary<string, string> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            return file is { Version: FileVersion, Tables: not null } ? file.Tables : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    /// <summary>Removes the saved table. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (Find(name) is null)
        {
            return $"There is no saved table called {name.Trim()}.";
        }

        tables.Remove(name.Trim());
        Write();
        return "";
    }

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Tables = new Dictionary<string, string>(tables) });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The tables are still kept for this run; the next start finds the file as it was.
            return;
        }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("tables")]
        public Dictionary<string, string>? Tables { get; set; }
    }
}
