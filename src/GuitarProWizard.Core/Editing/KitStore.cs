using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The kits the person saved under a name ("Save as my kit" in the Kit map window), kept in one file, kits.json, next to settings.json and tunings.json:
/// <c>{"version":1,"kits":{"My kit":[{"name":"Kick","sound":36,"line":9,"head":"Normal","id":36}]}}</c>; a piece without an id (an older file) has its number as id.
/// A file that cannot be read means no saved kits (a kit with a bad name, number or staff line is left out). Every change follows <see cref="KeptFile{TList}"/>.
/// </summary>
public sealed class KitStore
{
    private const string FileName = "kits.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private static KitStore? current;

    private readonly KeptFile<SortedDictionary<string, List<KitPiece>>> file;
    private SortedDictionary<string, List<KitPiece>> kits;

    public KitStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, Format, NoKits);
        kits = file.Read();
    }

    /// <summary>The kits of the person. Tests give it a folder of their own.</summary>
    public static KitStore Default
    {
        get => current ??= new KitStore();
        set => current = value;
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. kits.Keys.Order(Library.ShownText.Order)];

    /// <summary>The pieces saved under the name (any letter case), or null.</summary>
    public IReadOnlyList<KitPiece>? Find(string name) => kits.GetValueOrDefault(name.Trim());

    /// <summary>
    /// Saves the pieces under the name, replacing a saved kit of that name. <paramref name="listBefore"/> is the drum list they come from (see
    /// <see cref="KitMap.Check"/>). "" or the sentence that says why not.
    /// </summary>
    public string Save(string name, IReadOnlyList<KitPiece> pieces, IReadOnlyList<KitPiece>? listBefore = null)
    {
        string problem = ProblemOfSave(name, pieces, listBefore);
        if (problem.Length > 0)
        {
            return problem;
        }

        return Change(saved =>
        {
            saved.Remove(name.Trim()); // else the old capitals of the name stay
            saved[name.Trim()] = [.. pieces.Select(piece => piece with { Source = KitMap.NewPiece, Id = piece.DrumId })];
            return "";
        });
    }

    /// <summary>Why <see cref="Save"/> would refuse this name or these pieces, "" when it would not: the window asks this before its Replace question.</summary>
    public static string ProblemOfSave(string name, IReadOnlyList<KitPiece> pieces, IReadOnlyList<KitPiece>? listBefore = null) =>
        name.Trim().Length is 0 or > LongestName ? $"Give the kit a name of 1 to {LongestName} letters." : KitMap.Check(pieces, listBefore);

    /// <summary>Deletes a saved kit. "" or the sentence that says why not.</summary>
    public string Delete(string name) => Change(saved => saved.Remove(name.Trim()) ? "" : $"There is no saved kit called {name.Trim()}.");

    private string Change(Func<SortedDictionary<string, List<KitPiece>>, string> change) => file.Change(change, saved => kits = saved);

    private static SortedDictionary<string, List<KitPiece>> NoKits() => new(StringComparer.OrdinalIgnoreCase);

    private static SortedDictionary<string, List<KitPiece>>? Parse(string json)
    {
        if (JsonSerializer.Deserialize<StoreFile>(json) is not { Version: FileVersion, Kits: not null } file)
        {
            return null;
        }

        var read = NoKits();
        foreach (var (name, entries) in file.Kits.Where(kit => kit.Value is not null && kit.Value.All(entry => entry is not null)))
        {
            var pieces = entries.Select(entry => new KitPiece(entry.Name, entry.Sound, entry.Line, KitMap.HeadFrom(entry.Head), Id: entry.Id ?? entry.Sound)).ToList();
            // Two pieces on one number do not leave a kit out, so a saved kit cannot get lost; the Kit map refuses it on OK.
            if (name.Trim().Length is > 0 and <= LongestName && KitMap.CheckPieces(pieces).Length == 0)
            {
                read.AddUnderFreeName(name, pieces, LongestName);
            }
        }

        return read;
    }

    private static string Format(SortedDictionary<string, List<KitPiece>> saved)
    {
        var texts = saved.ToDictionary(entry => entry.Key, entry => entry.Value.Select(piece => new PieceEntry(piece.Name, piece.Sound, piece.StaffLine, KitMap.HeadWords[(int)piece.Head], piece.DrumId)).ToList());
        return JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Kits = texts });
    }

    private sealed record PieceEntry(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("sound")] int Sound,
        [property: JsonPropertyName("line")] int Line,
        [property: JsonPropertyName("head")] string Head,
        [property: JsonPropertyName("id")] int? Id);

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("kits")]
        public Dictionary<string, List<PieceEntry>>? Kits { get; set; }
    }
}
