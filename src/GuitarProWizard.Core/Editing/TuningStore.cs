using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The tunings the person saved under a name (3 to 10 notes, lowest string first), kept as tunings.json next to settings.json:
/// <c>{"version":1,"tunings":{"My drop":"C2 G2 C3 F3 A3 D4"}}</c>. It is a file of its own so that settings.json and every older version reading it
/// stay as they are. The built-in tunings of <see cref="Tunings"/> ("Drop D", "DADGAD") are always there and cannot be saved over, renamed or deleted.
/// A file that cannot be read means no saved tunings (a tuning that does not parse is left out); one that cannot be written keeps them for this run only.
/// </summary>
public sealed class TuningStore
{
    private const string FileName = "tunings.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private readonly string folder;
    private readonly SortedDictionary<string, int[]> tunings;

    public TuningStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        tunings = new SortedDictionary<string, int[]>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. tunings.Keys];

    /// <summary>The pitches saved under the name (any letter case), lowest string first, or null.</summary>
    public int[]? Find(string name) => tunings.GetValueOrDefault(name.Trim());

    /// <summary>True when the name is one of the built-in tunings of any string count (guitar or bass), or "Standard".</summary>
    public static bool IsBuiltIn(string name) => BuiltInNames().Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The tuning as text, "C2 G2 C3 F3 A3 D4".</summary>
    public static string TextOf(IEnumerable<int> lowToHigh) => string.Join(" ", lowToHigh.Select(NoteNames.ToName));

    /// <summary>Saves the pitches under the name, replacing a saved tuning of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, IReadOnlyList<int> lowToHigh)
    {
        string problem = CheckName(name);
        if (problem.Length == 0 && (lowToHigh.Count < Tunings.MinimumStrings || lowToHigh.Count > Tunings.MostStrings))
        {
            problem = $"A tuning has {Tunings.MinimumStrings} to {Tunings.MostStrings} strings.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        tunings[name.Trim()] = [.. lowToHigh];
        Write();
        return "";
    }

    /// <summary>Gives a saved tuning another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName)
    {
        if (Find(name) is not { } pitches)
        {
            return IsBuiltIn(name) ? BuiltInSentence(name) : $"There is no saved tuning called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        if (problem.Length == 0 && Find(newName) is not null && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A tuning called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        tunings.Remove(name.Trim());
        tunings[newName.Trim()] = pitches;
        Write();
        return "";
    }

    /// <summary>Deletes a saved tuning; a built-in one stays. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (IsBuiltIn(name))
        {
            return BuiltInSentence(name);
        }

        if (!tunings.Remove(name.Trim()))
        {
            return $"There is no saved tuning called {name.Trim()}.";
        }

        Write();
        return "";
    }

    private static string BuiltInSentence(string name) => $"{name.Trim()} is a built-in tuning: it cannot be changed or deleted.";

    private static string CheckName(string name)
    {
        if (name.Trim().Length is 0 or > LongestName)
        {
            return $"Give the tuning a name of 1 to {LongestName} letters.";
        }

        return IsBuiltIn(name) ? BuiltInSentence(name) : "";
    }

    private static IEnumerable<string> BuiltInNames() =>
        Enumerable.Range(Tunings.MinimumStrings, Tunings.MostStrings - Tunings.MinimumStrings + 1)
            .SelectMany(count => Tunings.NamedFor(count, isBass: false).Concat(Tunings.NamedFor(count, isBass: true)))
            .Select(tuning => tuning.Name)
            .Append("Standard");

    private static Dictionary<string, int[]> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            var read = new Dictionary<string, int[]>();
            foreach (var (name, text) in file is { Version: FileVersion, Tunings: not null } ? file.Tunings : [])
            {
                if (CheckName(name).Length == 0 && Tunings.TryParseCustom(text, out int[] pitches, out _))
                {
                    read[name] = pitches;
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
            var texts = tunings.ToDictionary(entry => entry.Key, entry => TextOf(entry.Value));
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Tunings = texts });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The tunings are still kept for this run; the next start finds the file as it was.
            return;
        }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("tunings")]
        public Dictionary<string, string>? Tunings { get; set; }
    }
}
