using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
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

    private readonly KeptFile<Dictionary<string, List<Entry>>> file;

    public TrackColourStore(string? folder = null) => file = new(folder, FileName, Parse, Format, () => []);

    /// <summary>Remembers the score's track colours under the file's path (replacing what was there); nothing is written for a song that has none and had none.</summary>
    public void Save(string path, Score score)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        string key = SongEntries.KeyOf(path);
        var names = TrackMarks.NamesOf(score);
        var entries = TrackColours.WithColour(score).Select(track => new Entry { Track = (int)track.Index, Colour = TrackColours.Of(track)!.Value, Names = names }).ToList();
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

    /// <summary>The paths colours are kept for.</summary>
    public IEnumerable<string> Paths => file.Read().Keys;

    /// <summary>True when colours are kept for the song's path.</summary>
    public bool Has(string path) => file.Read().ContainsKey(SongEntries.KeyOf(path));

    /// <summary>The song file was renamed: what is kept for it goes with it.</summary>
    public void Rename(string oldPath, string newPath) => SongEntries.Rename(file, oldPath, newPath);

    /// <summary>The songs folder moved: each song keeps its colours at its new place.</summary>
    public void Follow(FolderMove move) => SongEntries.Follow(file, move);

    /// <summary>A copy of the song was moved away: the file that stays takes its colours when it has none. True when the two differ.</summary>
    public bool Carry(string copyPath, string keptPath) => SongEntries.Carry(file, copyPath, keptPath);

    /// <summary>The song file was deleted: what is kept for it goes too.</summary>
    public void Remove(string path) => SongEntries.Remove(file, path);

    /// <summary>Gives the score's tracks the colours saved under the file's path (a colour that no longer fits is left out).</summary>
    public void Load(string path, Score score)
    {
        if (string.IsNullOrEmpty(path) || !file.Read().TryGetValue(SongEntries.KeyOf(path), out var entries))
        {
            return;
        }

        foreach (var entry in entries.Where(entry => entry.Colour >= 0 && entry.Colour < TrackColours.Names.Count))
        {
            if (TrackMarks.Find(score, entry.Names, entry.Track) is { } track)
            {
                TrackColours.Set(track, entry.Colour);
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

        [JsonPropertyName("colour")]
        public int Colour { get; set; }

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
