using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The parts of a song (<see cref="SongParts"/>), kept per file as song-parts.json next to settings.json:
/// <c>{"version":1,"songs":{"C:\\Songs\\A.GP":[{"name":"Guitar","tracks":[0,2]}]}}</c>. A Guitar Pro file has no room for them, so a save calls
/// <see cref="Save"/> with the file's path and opening that file calls <see cref="Load"/>. A song without parts leaves no entry. A file that cannot be read
/// means no parts; one that cannot be written loses them (the song itself is never affected).
/// </summary>
public sealed class PartStore
{
    private const string FileName = "song-parts.json";
    private const int FileVersion = 1;

    private readonly KeptFile<Dictionary<string, List<Entry>>> file;

    public PartStore(string? folder = null) => file = new(folder, FileName, Parse, Format, () => []);

    /// <summary>Remembers the score's parts under the file's path (replacing what was there).</summary>
    public void Save(string path, Score score)
    {
        string key = SongEntries.KeyOf(path);
        var entries = SongParts.Of(score)
            .Select(part => new Entry { Name = part.Name, Tracks = [.. SongParts.IndexesOf(score, part)] })
            .ToList();
        // A file that cannot be read or written is left as it is; the song itself was saved.
        file.Change(songs =>
        {
            if (entries.Count == 0)
            {
                return songs.Remove(key) ? "" : null;
            }

            songs[key] = entries;
            return "";
        });
    }

    /// <summary>The song file was renamed: what is kept for it goes with it.</summary>
    public void Rename(string oldPath, string newPath) => SongEntries.Rename(file, oldPath, newPath);

    /// <summary>The songs folder moved: each song keeps its parts at its new place.</summary>
    public void Follow(FolderMove move) => SongEntries.Follow(file, move);

    /// <summary>The song file was deleted: what is kept for it goes too.</summary>
    public void Remove(string path) => SongEntries.Remove(file, path);

    /// <summary>Gives the score the parts saved under the file's path (a part whose tracks are all gone is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !file.Read().TryGetValue(SongEntries.KeyOf(path), out var entries))
        {
            return;
        }

        foreach (var entry in entries)
        {
            var tracks = entry.Tracks.Where(index => index >= 0 && index < score.Tracks.Count).Select(index => score.Tracks[index]).ToList();
            if (tracks.Count > 0 && SongParts.Add(score, entry.Name, out var part).Length == 0)
            {
                part!.Tracks.Clear();
                part.Tracks.AddRange(tracks);
            }
        }
    }

    private static Dictionary<string, List<Entry>>? Parse(string json) =>
        JsonSerializer.Deserialize<StoreFile>(json) is { Version: FileVersion, Songs: not null } read ? read.Songs : null;

    private static string Format(Dictionary<string, List<Entry>> songs) => JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Songs = songs });

    private sealed class Entry
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("tracks")]
        public List<int> Tracks { get; set; } = [];
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("songs")]
        public Dictionary<string, List<Entry>>? Songs { get; set; }
    }
}
