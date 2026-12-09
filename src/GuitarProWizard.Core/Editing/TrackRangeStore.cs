using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The pitch ranges the person gave the tracks of a song (<see cref="TrackRanges"/>), kept per file as track-ranges.json next to settings.json:
/// <c>{"version":1,"songs":{"C:\\Songs\\a.gp":[{"track":0,"low":36,"high":88}]}}</c>. Guitar Pro and MIDI files have no room for them, so a save
/// calls <see cref="Save"/> with the file's path and opening that file calls <see cref="Load"/>. A song without ranges leaves no entry. A file that cannot be
/// read means no ranges; one that cannot be written loses them (the song itself is never affected).
/// </summary>
public sealed class TrackRangeStore
{
    private const string FileName = "track-ranges.json";
    private const int FileVersion = 1;

    private readonly string folder;

    public TrackRangeStore(string? folder = null) =>
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);

    /// <summary>Remembers the score's custom ranges under the file's path (replacing what was there); nothing is written for a song that has none and had none.</summary>
    public void Save(string path, Score score)
    {
        var songs = Read();
        string key = KeyOf(path);
        var entries = TrackRanges.WithCustomRange(score)
            .Select(track => new Entry { Track = (int)track.Index, Low = TrackRanges.Custom(track)!.Low, High = TrackRanges.Custom(track)!.High })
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

    /// <summary>Gives the score's tracks the ranges saved under the file's path (a range that no longer fits is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !Read().TryGetValue(KeyOf(path), out var entries))
        {
            return;
        }

        foreach (var entry in entries.Where(entry => entry.Track >= 0 && entry.Track < score.Tracks.Count))
        {
            var range = new PitchRange(entry.Low, entry.High);
            if (range.Problem().Length == 0)
            {
                TrackRanges.Set(score.Tracks[entry.Track], range);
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
            // The ranges of this save are lost; the song itself was saved.
            return;
        }
    }

    private sealed class Entry
    {
        [JsonPropertyName("track")]
        public int Track { get; set; }

        [JsonPropertyName("low")]
        public int Low { get; set; }

        [JsonPropertyName("high")]
        public int High { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("songs")]
        public Dictionary<string, List<Entry>>? Songs { get; set; }
    }
}
