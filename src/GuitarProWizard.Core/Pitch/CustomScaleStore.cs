using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// The scales the person made and saved under a name ("My scales"), kept as custom-scales.json next to settings.json:
/// <c>{"version":1,"scales":{"My minor":"0 2 3 5 7 9 10"}}</c> (semitones above the root). Every scale list offers them after
/// the built-in scales (<see cref="ScaleCatalog"/>). A name of a built-in scale, or a word a list already uses, cannot be
/// taken. A file that cannot be read means no saved scales; one that cannot be written keeps them for this run only.
/// </summary>
public sealed class CustomScaleStore
{
    public const int LongestName = 40;
    private const string FileName = "custom-scales.json";
    private const int FileVersion = 1;
    private const int LeastNotes = 2;
    private const int RootBit = 1;
    private const int AllTwelveNotes = (1 << MusicLimits.SemitonesPerOctave) - 1;

    /// <summary>Words the scale lists use for choices of their own ("Custom", "Song key", "Off").</summary>
    private static readonly string[] ListWords = [ScaleTable.CustomName, "Song key", "Off"];

    private readonly string folder;
    private readonly SortedDictionary<string, int> scales;

    public CustomScaleStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        scales = new SortedDictionary<string, int>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. scales.Keys];

    /// <summary>The scale saved under the name (any letter case), or null.</summary>
    public Scale? Find(string? name) =>
        name is not null && scales.TryGetValue(name.Trim(), out int mask) ? new Scale(scales.Keys.First(key => string.Equals(key, name.Trim(), StringComparison.OrdinalIgnoreCase)), mask) : null;

    /// <summary>The mask of a set of notes in semitones above the root (0 to 11).</summary>
    public static int MaskOf(IEnumerable<int> semitonesAboveRoot) =>
        semitonesAboveRoot.Aggregate(0, (mask, semitones) => mask | (1 << KeyNames.Modulo(semitones, MusicLimits.SemitonesPerOctave)));

    /// <summary>Saves the notes under the name, replacing a saved scale of that name. "" or the sentence that says why not.</summary>
    public string Save(string name, int mask)
    {
        string problem = CheckName(name);
        if (problem.Length == 0)
        {
            problem = CheckNotes(mask);
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        scales[name.Trim()] = mask;
        Write();
        return "";
    }

    /// <summary>Gives a saved scale another name; the new name must be free. "" or the sentence that says why not.</summary>
    public string Rename(string name, string newName)
    {
        if (Find(name) is not { } scale)
        {
            return $"There is no saved scale called {name.Trim()}.";
        }

        string problem = CheckName(newName);
        bool isOtherName = !string.Equals(name.Trim(), newName.Trim(), StringComparison.OrdinalIgnoreCase);
        if (problem.Length == 0 && isOtherName && Find(newName) is not null)
        {
            problem = $"A scale called {newName.Trim()} is already saved.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        scales.Remove(name.Trim());
        scales[newName.Trim()] = scale.Mask;
        Write();
        return "";
    }

    /// <summary>Deletes a saved scale. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (!scales.Remove(name.Trim()))
        {
            return $"There is no saved scale called {name.Trim()}.";
        }

        Write();
        return "";
    }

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

    private static Dictionary<string, int> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            var read = new Dictionary<string, int>();
            foreach (var (name, text) in file is { Version: FileVersion, Scales: not null } ? file.Scales : [])
            {
                if (TryParseNotes(text, out int mask) && CheckName(name).Length == 0 && CheckNotes(mask).Length == 0)
                {
                    read[name.Trim()] = mask;
                }
            }

            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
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

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            var texts = scales.ToDictionary(entry => entry.Key, entry => string.Join(" ", new Scale(entry.Key, entry.Value).Intervals));
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Scales = texts });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The scales are still kept for this run; the next start finds the file as it was.
            return;
        }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("scales")]
        public Dictionary<string, string>? Scales { get; set; }
    }
}
