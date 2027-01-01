using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The tunings the person saved under a name (3 to 10 notes, lowest string first), kept as tunings.json next to settings.json:
/// <c>{"version":1,"tunings":{"My drop":"C2 G2 C3 F3 A3 D4"}}</c>. It is a file of its own so that settings.json and every older version reading it
/// stay as they are. The built-in tunings of <see cref="Tunings"/> ("Drop D", "DADGAD") are always there and cannot be saved over, renamed or deleted;
/// their names are taken for their own number of strings only.
/// A file that cannot be read means no saved tunings (a tuning that does not parse is left out). Every change follows <see cref="KeptFile{TList}"/>.
/// </summary>
public sealed class TuningStore
{
    private const string FileName = "tunings.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;
    private const int GuitarAndBassStrings = 6;

    private readonly KeptFile<SortedDictionary<string, int[]>> file;
    private SortedDictionary<string, int[]> tunings;

    public TuningStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoTunings);
        tunings = file.Read();
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. tunings.Keys.Order(Library.ShownText.Order)];

    /// <summary>The pitches saved under the name (any letter case), lowest string first, or null.</summary>
    public int[]? Find(string name) => tunings.GetValueOrDefault(name.Trim());

    /// <summary>True when the name is one of the built-in tunings of any string count (guitar or bass), or "Standard".</summary>
    public static bool IsBuiltIn(string name) =>
        Enumerable.Range(Tunings.MinimumStrings, Tunings.MostStrings - Tunings.MinimumStrings + 1).Any(count => IsBuiltIn(name, count, withBass: true));

    private static bool IsBuiltIn(string name, int stringCount, bool withBass) =>
        BuiltInNames(stringCount, withBass).Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The tuning as text, "C2 G2 C3 F3 A3 D4".</summary>
    public static string TextOf(IEnumerable<int> lowToHigh) => string.Join(" ", lowToHigh.Select(NoteNames.ToName));

    /// <summary>Saves the pitches under the name, replacing a saved tuning of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, IReadOnlyList<int> lowToHigh)
    {
        string problem = CheckName(name, lowToHigh);
        if (problem.Length == 0 && (lowToHigh.Count < Tunings.MinimumStrings || lowToHigh.Count > Tunings.MostStrings))
        {
            problem = $"A tuning has {Tunings.MinimumStrings} to {Tunings.MostStrings} strings.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = [.. lowToHigh];
            return "";
        });
    }

    /// <summary>Gives a saved tuning another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName) => Change(saved => RenameIn(saved, name, newName));

    /// <summary>Why <see cref="Rename"/> would refuse, tried on a copy of the list; nothing is saved.</summary>
    public string RenameProblem(string name, string newName) => RenameIn(new(tunings, StringComparer.OrdinalIgnoreCase), name, newName);

    private static string RenameIn(SortedDictionary<string, int[]> saved, string name, string newName)
    {
        if (saved.GetValueOrDefault(name.Trim()) is not { } pitches)
        {
            return IsBuiltIn(name) ? BuiltInSentence(name) : $"There is no saved tuning called {name.Trim()}.";
        }

        string problem = CheckName(newName, pitches);
        if (problem.Length == 0 && saved.ContainsKey(newName.Trim()) && !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            problem = $"A tuning called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved.Remove(name.Trim());
        saved[newName.Trim()] = pitches;
        return "";
    }

    /// <summary>Deletes a saved tuning; a built-in one stays. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => DeleteIn(saved, name));

    private static string DeleteIn(SortedDictionary<string, int[]> saved, string name)
    {
        if (saved.Remove(name.Trim()))
        {
            return "";
        }

        return IsBuiltIn(name) ? BuiltInSentence(name) : $"There is no saved tuning called {name.Trim()}.";
    }

    private string Change(Func<SortedDictionary<string, int[]>, string> change) => file.Change(change, saved => tunings = saved);

    private static string BuiltInSentence(string name) => $"{name.Trim()} is a built-in tuning: it cannot be changed or deleted.";

    private static string CheckName(string name, IReadOnlyList<int> lowToHigh)
    {
        if (name.Trim().Length is 0 or > LongestName)
        {
            return $"Give the tuning a name of 1 to {LongestName} letters.";
        }

        // Six strings are a guitar or a bass: the bass names are taken only for pitches a bass has, so a guitarist can save a "Drop A".
        bool withBass = lowToHigh.Count != GuitarAndBassStrings || lowToHigh.All(pitch => pitch <= Tunings.HighestBassString);
        return IsBuiltIn(name, lowToHigh.Count, withBass) ? BuiltInSentence(name) : "";
    }

    private static IEnumerable<string> BuiltInNames(int stringCount, bool withBass) =>
        Tunings.NamedFor(stringCount, isBass: false).Concat(withBass ? Tunings.NamedFor(stringCount, isBass: true) : [])
            .Select(tuning => tuning.Name)
            .Append("Standard");

    private static SortedDictionary<string, int[]> NoTunings() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, int[]>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json) is not { Version: FileVersion, Tunings: not null } file)
        {
            return null;
        }

        var read = NoTunings();
        foreach (var (name, text) in file.Tunings)
        {
            if (text is not null && Tunings.TryParseCustom(text, out int[] pitches, out _) && CheckName(name, pitches).Length == 0)
            {
                read.AddUnderFreeName(name, pitches, LongestName);
            }
        }

        return read;
    }

    private static string Format(SortedDictionary<string, int[]> saved)
    {
        var texts = saved.ToDictionary(entry => entry.Key, entry => TextOf(entry.Value));
        return JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Tunings = texts });
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("tunings")]
        public Dictionary<string, string>? Tunings { get; set; }
    }
}
