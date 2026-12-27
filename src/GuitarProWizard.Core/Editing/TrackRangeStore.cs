using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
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

    private readonly KeptFile<Dictionary<string, List<Entry>>> file;

    public TrackRangeStore(string? folder = null) => file = new(folder, FileName, Parse, Format, () => []);

    /// <summary>Remembers the score's custom ranges under the file's path (replacing what was there); nothing is written for a song that has none and had none.</summary>
    public void Save(string path, Score score)
    {
        string key = SongEntries.KeyOf(path);
        var names = TrackMarks.NamesOf(score);
        var entries = TrackRanges.WithCustomRange(score)
            .Select(track => new Entry { Track = (int)track.Index, Low = TrackRanges.Custom(track)!.Low, High = TrackRanges.Custom(track)!.High, Names = names })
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

    /// <summary>The paths ranges are kept for.</summary>
    public IEnumerable<string> Paths => file.Read().Keys;

    /// <summary>The song file was renamed: what is kept for it goes with it.</summary>
    public void Rename(string oldPath, string newPath) => SongEntries.Rename(file, oldPath, newPath);

    /// <summary>The songs folder moved: each song keeps its ranges at its new place.</summary>
    public void Follow(FolderMove move) => SongEntries.Follow(file, move);

    /// <summary>A copy of the song was moved away: the file that stays takes its ranges when it has none. True when the two differ.</summary>
    public bool Carry(string copyPath, string keptPath) => SongEntries.Carry(file, copyPath, keptPath);

    /// <summary>The song file was deleted: what is kept for it goes too.</summary>
    public void Remove(string path) => SongEntries.Remove(file, path);

    /// <summary>Gives the score's tracks the ranges saved under the file's path (a range that no longer fits is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !file.Read().TryGetValue(SongEntries.KeyOf(path), out var entries))
        {
            return;
        }

        foreach (var entry in entries)
        {
            var range = new PitchRange(entry.Low, entry.High);
            if (range.Problem().Length == 0 && TrackMarks.Find(score, entry.Names, entry.Track) is { } track)
            {
                TrackRanges.Set(track, range);
            }
        }
    }

    private static Dictionary<string, List<Entry>>? Parse(string json) =>
        JsonSerializer.Deserialize<StoreFile>(json) is { Version: FileVersion, Songs: not null } read ? KeptEntries.WholeLists(read.Songs, entry => true) : null;

    private static string Format(Dictionary<string, List<Entry>> songs) => JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Songs = songs });

    private sealed class Entry
    {
        [JsonPropertyName("track")]
        public int Track { get; set; }

        [JsonPropertyName("low")]
        public int Low { get; set; }

        [JsonPropertyName("high")]
        public int High { get; set; }

        // Not in the files of earlier versions of the app.
        [JsonPropertyName("names")]
        public List<string>? Names { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("songs")]
        public Dictionary<string, List<Entry>>? Songs { get; set; }
    }
}
