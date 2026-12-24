using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The kits the person saved under a name ("Save as my kit" in the Kit map window), kept in one file, kits.json, next to settings.json and tunings.json:
/// <c>{"version":1,"kits":{"My kit":[{"name":"Kick","sound":36,"line":9,"head":"Normal","id":36}]}}</c>; a piece without an id (an older file) has its number as id.
/// A file that cannot be read means no saved kits (a kit with a bad name, number or staff line is left out); one that cannot be written keeps the kits for this run only.
/// </summary>
public sealed class KitStore
{
    private const string FileName = "kits.json";
    private const int FileVersion = 1;
    private const int LongestName = 40;

    private static KitStore? current;

    private readonly string folder;
    private readonly SortedDictionary<string, List<KitPiece>> kits;

    public KitStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        kits = new SortedDictionary<string, List<KitPiece>>(Read(this.folder), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The kits of the person. Tests give it a folder of their own.</summary>
    public static KitStore Default
    {
        get => current ??= new KitStore();
        set => current = value;
    }

    /// <summary>The saved names, in alphabetical order.</summary>
    public IReadOnlyList<string> Names => [.. kits.Keys];

    /// <summary>The pieces saved under the name (any letter case), or null.</summary>
    public IReadOnlyList<KitPiece>? Find(string name) => kits.GetValueOrDefault(name.Trim());

    /// <summary>
    /// Saves the pieces under the name, replacing a saved kit of that name. <paramref name="listBefore"/> is the drum list they come from (see
    /// <see cref="KitMap.Check"/>). "" or the sentence that says why not.
    /// </summary>
    public string Save(string name, IReadOnlyList<KitPiece> pieces, IReadOnlyList<KitPiece>? listBefore = null)
    {
        string problem = name.Trim().Length is 0 or > LongestName ? $"Give the kit a name of 1 to {LongestName} letters." : KitMap.Check(pieces, listBefore);
        if (problem.Length > 0)
        {
            return problem;
        }

        kits[name.Trim()] = [.. pieces.Select(piece => piece with { Source = KitMap.NewPiece, Id = piece.DrumId })];
        Write();
        return "";
    }

    /// <summary>Deletes a saved kit. "" or the sentence that says why not.</summary>
    public string Delete(string name)
    {
        if (!kits.Remove(name.Trim()))
        {
            return $"There is no saved kit called {name.Trim()}.";
        }

        Write();
        return "";
    }

    private static Dictionary<string, List<KitPiece>> Read(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            var read = new Dictionary<string, List<KitPiece>>();
            foreach (var (name, entries) in file is { Version: FileVersion, Kits: not null } ? file.Kits : [])
            {
                var pieces = entries.Select(entry => new KitPiece(entry.Name, entry.Sound, entry.Line, KitMap.HeadFrom(entry.Head), Id: entry.Id ?? entry.Sound)).ToList();
                // Two pieces on one number do not leave a kit out, so a saved kit cannot get lost; the Kit map refuses it on OK.
                if (name.Trim().Length is > 0 and <= LongestName && KitMap.CheckPieces(pieces).Length == 0)
                {
                    read[name] = pieces;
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
            var texts = kits.ToDictionary(entry => entry.Key, entry => entry.Value.Select(piece => new PieceEntry(piece.Name, piece.Sound, piece.StaffLine, KitMap.HeadWords[(int)piece.Head], piece.DrumId)).ToList());
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Kits = texts });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The kits are still kept for this run; the next start finds the file as it was.
            return;
        }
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
