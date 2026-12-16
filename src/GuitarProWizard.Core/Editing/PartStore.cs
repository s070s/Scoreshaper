using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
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

    private readonly string folder;

    public PartStore(string? folder = null) =>
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);

    /// <summary>Remembers the score's parts under the file's path (replacing what was there).</summary>
    public void Save(string path, Score score)
    {
        var songs = Read();
        string key = KeyOf(path);
        var entries = SongParts.Of(score)
            .Select(part => new Entry { Name = part.Name, Tracks = [.. SongParts.IndexesOf(score, part)] })
            .ToList();
        if (entries.Count > 0)
        {
            songs[key] = entries;
            Write(songs);
        }
        else if (songs.Remove(key))
        {
            Write(songs);
        }
    }

    /// <summary>Gives the score the parts saved under the file's path (a part whose tracks are all gone is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !Read().TryGetValue(KeyOf(path), out var entries))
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

    private static string KeyOf(string path) => Path.GetFullPath(path).ToUpperInvariant();

    private Dictionary<string, List<Entry>> Read()
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var file = File.Exists(path) ? JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(path)) : null;
            return file is { Version: FileVersion, Songs: not null } ? file.Songs : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Write(Dictionary<string, List<Entry>> songs)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Songs = songs });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The parts of this save are lost; the song itself was saved.
            return;
        }
    }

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
