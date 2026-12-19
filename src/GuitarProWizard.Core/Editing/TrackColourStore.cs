using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The colours the person gave the tracks of a song (<see cref="TrackColours"/>), kept per file as track-colours.json next to settings.json:
/// <c>{"version":1,"songs":{"C:\\SONGS\\A.GP":[{"track":0,"colour":3}]}}</c>. A song file cannot hold them, so choosing a colour and every save call <see cref="Save"/> with the
/// file's path and opening that file calls <see cref="Load"/>. A song without colours leaves no entry. A file that cannot be read means no colours; one that cannot be written
/// loses them (the song itself is never affected).
/// </summary>
public sealed class TrackColourStore
{
    private const string FileName = "track-colours.json";
    private const int FileVersion = 1;

    private readonly string folder;

    public TrackColourStore(string? folder = null) =>
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);

    /// <summary>Remembers the score's track colours under the file's path (replacing what was there); nothing is written for a song that has none and had none.</summary>
    public void Save(string path, Score score)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var songs = Read();
        string key = KeyOf(path);
        var entries = TrackColours.WithColour(score).Select(track => new Entry { Track = (int)track.Index, Colour = TrackColours.Of(track)!.Value }).ToList();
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

    /// <summary>Gives the score's tracks the colours saved under the file's path (a colour that no longer fits is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !Read().TryGetValue(KeyOf(path), out var entries))
        {
            return;
        }

        foreach (var entry in entries.Where(entry => entry.Track >= 0 && entry.Track < score.Tracks.Count && entry.Colour >= 0 && entry.Colour < TrackColours.Names.Count))
        {
            TrackColours.Set(score.Tracks[entry.Track], entry.Colour);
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
            // The colours of this change are lost; the song itself is not affected.
            return;
        }
    }

    private sealed class Entry
    {
        [JsonPropertyName("track")]
        public int Track { get; set; }

        [JsonPropertyName("colour")]
        public int Colour { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("songs")]
        public Dictionary<string, List<Entry>>? Songs { get; set; }
    }
}
