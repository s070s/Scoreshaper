using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// The scales the person made and saved under a name ("My scales"), kept as custom-scales.json next to settings.json:
/// <c>{"version":1,"scales":{"My minor":"0 2 3 5 7 9 10"}}</c> (semitones above the root). Every scale list offers them after
/// the built-in scales (<see cref="ScaleCatalog"/>). A name of a built-in scale, or a word a list already uses, cannot be
/// taken. A file that cannot be read means no saved scales; every change follows <see cref="KeptFile{TList}"/>.
/// </summary>
public sealed class CustomScaleStore
{
    public const int LongestName = 40;
    private const string FileName = "custom-scales.json";
    private const int FileVersion = 1;
    private const int LeastNotes = 2;
    private const int RootBit = 1;
    private const int AllTwelveNotes = (1 << MusicLimits.SemitonesPerOctave) - 1;

    /// <summary>Words the scale lists use for choices of their own ("Custom", "Song key", "Selected notes", "Off").</summary>
    private static readonly string[] ListWords = [ScaleTable.CustomName, ScaleCatalog.SongKeyWord, ScaleCatalog.SelectedNotesWord, ScaleCatalog.OffWord, ScaleCatalog.MyScalesLine];

    private readonly KeptFile<SortedDictionary<string, int>> file;
    private SortedDictionary<string, int> scales;

    public CustomScaleStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoScales);
        scales = file.Read();
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. scales.Keys.Order(Library.ShownText.Order)];

    /// <summary>The scale saved under the name (any letter case), or null.</summary>
    public Scale? Find(string? name) =>
        name is not null && scales.TryGetValue(name.Trim(), out int mask) ? new Scale(scales.Keys.First(key => string.Equals(key, name.Trim(), StringComparison.OrdinalIgnoreCase)), mask) : null;

    /// <summary>The mask of a set of notes in semitones above the root (0 to 11).</summary>
    public static int MaskOf(IEnumerable<int> semitonesAboveRoot) =>
        semitonesAboveRoot.Aggregate(0, (mask, semitones) => mask | (1 << KeyNames.Modulo(semitones, MusicLimits.SemitonesPerOctave)));

    /// <summary>Saves the notes under the name, replacing a saved scale of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, int mask)
    {
        string problem = ProblemOfSave(name, mask);
        if (problem.Length > 0)
        {
            return problem;
        }

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = mask;
            return "";
        });
    }

    /// <summary>Why <see cref="Save"/> would refuse this name or these notes, "" when it would not: the window asks this before its Replace question.</summary>
    public static string ProblemOfSave(string name, int mask)
    {
        string problem = CheckName(name);
        return problem.Length > 0 ? problem : CheckNotes(mask);
    }

    /// <summary>What a rename leaves open: "" when the ticked notes are those saved under the name, else that they still need Save.</summary>
    public string UnsavedNotesSentence(string name, int mask) =>
        Find(name) is { } saved && MaskOf(saved.Intervals) != mask ? "Renamed. The changed notes are not saved yet: press Save." : "";

    /// <summary>A free name for a copy of the scale: "Lydian (2)".</summary>
    public string CopyNameOf(string name)
    {
        for (int number = 2; ; number++)
        {
            string ending = $" ({number})";
            string copy = TextCut.At(name.Trim(), LongestName - ending.Length).TrimEnd() + ending;
            if (Find(copy) is null && CheckName(copy).Length == 0)
            {
                return copy;
            }
        }
    }

    /// <summary>Gives a saved scale another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName) => Change(saved => RenameIn(saved, name, newName));

    private static string RenameIn(SortedDictionary<string, int> saved, string name, string newName)
    {
        if (!saved.TryGetValue(name.Trim(), out int mask))
        {
            return $"There is no saved scale called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        bool isOtherName = !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase);
        if (problem.Length == 0 && isOtherName && saved.ContainsKey(newName.Trim()))
        {
            problem = $"A scale called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        saved.Remove(name.Trim());
        saved[newName.Trim()] = mask;
        return "";
    }

    /// <summary>Deletes a saved scale. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => saved.Remove(name.Trim()) ? "" : $"There is no saved scale called {name.Trim()}.");

    private string Change(Func<SortedDictionary<string, int>, string> change) => file.Change(change, saved => scales = saved);

    private static string CheckName(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length is 0 or > LongestName)
        {
            return $"Give the scale a name of 1 to {LongestName} letters.";
        }

        bool isTaken = ScaleTable.Find(trimmed) is not null || ListWords.Contains(trimmed, StringComparer.OrdinalIgnoreCase);
        return isTaken ? $"{trimmed} is already a name in the scale lists: choose another name." : "";
    }

    private static string CheckNotes(int mask)
    {
        bool isValid = mask is > 0 and <= AllTwelveNotes && (mask & RootBit) != 0 && int.PopCount(mask) >= LeastNotes;
        return isValid ? "" : "A scale needs its root and at least one other note.";
    }

    private static SortedDictionary<string, int> NoScales() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, int>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json) is not { Version: FileVersion, Scales: not null } file)
        {
            return null;
        }

        var read = NoScales();
        foreach (var (name, text) in file.Scales)
        {
            string readName = ReadName(name);
            if (TryParseNotes(text, out int mask) && CheckName(readName).Length == 0 && CheckNotes(mask).Length == 0)
            {
                read.AddUnderFreeName(readName, mask, LongestName);
            }
        }

        return read;
    }

    /// <summary>An older version let a scale be saved as "Selected notes", which the pane now uses itself: it is kept, under a name that says it is the saved one.</summary>
    private static string ReadName(string name)
    {
        string trimmed = name.Trim();
        return string.Equals(trimmed, ScaleCatalog.SelectedNotesWord, StringComparison.OrdinalIgnoreCase) ? $"{trimmed} (saved)" : trimmed;
    }

    private static string Format(SortedDictionary<string, int> saved)
    {
        var texts = saved.ToDictionary(entry => entry.Key, entry => string.Join(" ", new Scale(entry.Key, entry.Value).Intervals));
        return JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Scales = texts });
    }

    private static bool TryParseNotes(string? text, out int mask)
    {
        mask = 0;
        foreach (string part in (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out int semitones) || semitones is < 0 or >= MusicLimits.SemitonesPerOctave)
            {
                return false;
            }

            mask |= 1 << semitones;
        }

        return mask > 0;
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("scales")]
        public Dictionary<string, string>? Scales { get; set; }
    }
}
