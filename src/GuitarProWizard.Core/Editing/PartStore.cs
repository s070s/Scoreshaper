using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The parts of a song (<see cref="SongParts"/>), kept per file as song-parts.json next to settings.json:
/// <c>{"version":1,"songs":{"C:\\Songs\\A.GP":[{"name":"Guitar","tracks":[0,2]}]},"views":{"C:\\Songs\\A.GP":{"barsPerLine":3,"everyBar":true}}}</c>. A Guitar
/// Pro file has no room for parts, and its number of bars per line and its bar numbers do not say whether they were chosen, so a save calls
/// <see cref="Save"/> with the file's path and opening that file calls <see cref="Load"/>. A song with nothing to keep leaves no entry. A file that cannot be
/// read means nothing is kept; one that cannot be written loses it (the song itself is never affected).
/// </summary>
public sealed class PartStore
{
    private const string FileName = "song-parts.json";
    private const int FileVersion = 1;

    private readonly KeptFile<StoreFile> file;

    public PartStore(string? folder = null) => file = new(folder, FileName, Parse, Format, () => new StoreFile());

    /// <summary>After a save of the song: remembers its parts and its chosen view under the file's path (replacing what was there).</summary>
    public void Save(string path, Score score)
    {
        SaveParts(path, score);
        SaveView(path, score);
    }

    /// <summary>Remembers only the parts: the view goes with a save of the song.</summary>
    public void SaveParts(string path, Score score)
    {
        string key = SongEntries.KeyOf(path);
        var names = TrackMarks.NamesOf(score);
        var entries = SongParts.Of(score)
            .Select(part => new Entry { Name = part.Name, Tracks = [.. SongParts.IndexesOf(score, part)], Names = names })
            .ToList();
        // A file that cannot be read or written is left as it is; the song itself was saved.
        file.Change(kept =>
        {
            if (entries.Count == 0)
            {
                return kept.Songs.Remove(key) ? "" : null;
            }

            kept.Songs[key] = entries;
            return "";
        });
    }

    private void SaveView(string path, Score score)
    {
        string key = SongEntries.KeyOf(path);
        int bars = BarsPerLineChoice.Of(score);
        var view = new View
        {
            // Every other number says itself in the file that it was chosen.
            BarsPerLine = BarsPerLineChoice.IsUnclear(bars) ? bars : 0,
            EveryBar = BarNumberChoice.IsChosen(score) && score.Stylesheet.BarNumberDisplay == BarNumberDisplay.AllBars,
        };
        file.Change(kept =>
        {
            if (view.BarsPerLine == 0 && !view.EveryBar)
            {
                return kept.Views.Remove(key) ? "" : null;
            }

            kept.Views[key] = view;
            return "";
        });
    }

    /// <summary>The paths something is kept for.</summary>
    public IEnumerable<string> Paths
    {
        get
        {
            var kept = file.Read();
            return kept.Songs.Keys.Concat(kept.Views.Keys);
        }
    }

    /// <summary>True when parts are kept for the song's path.</summary>
    public bool HasParts(string path) => file.Read().Songs.ContainsKey(SongEntries.KeyOf(path));

    /// <summary>The song file was renamed: what is kept for it goes with it.</summary>
    public void Rename(string oldPath, string newPath) => file.Change(kept =>
    {
        bool hasNewParts = SongEntries.RenameIn(kept.Songs, oldPath, newPath);
        bool hasNewView = SongEntries.RenameIn(kept.Views, oldPath, newPath);
        return hasNewParts || hasNewView ? "" : null;
    });

    /// <summary>The songs folder moved: each song keeps its parts and view at its new place.</summary>
    public void Follow(FolderMove move) => file.Change(kept =>
    {
        bool hasMovedParts = SongEntries.FollowIn(kept.Songs, move);
        bool hasMovedViews = SongEntries.FollowIn(kept.Views, move);
        return hasMovedParts || hasMovedViews ? "" : null;
    });

    /// <summary>A copy of the song was moved away: the file that stays takes what it lacks. True when the two differ.</summary>
    public bool Carry(string copyPath, string keptPath)
    {
        bool isDifferent = false;
        file.Change(kept =>
        {
            bool hasNewParts = SongEntries.CarryIn(kept.Songs, copyPath, keptPath, out bool partsDiffer);
            bool hasNewView = SongEntries.CarryIn(kept.Views, copyPath, keptPath, out bool viewsDiffer);
            isDifferent = partsDiffer || viewsDiffer;
            return hasNewParts || hasNewView ? "" : null;
        });
        return isDifferent;
    }

    /// <summary>The song file was deleted: what is kept for it goes too.</summary>
    public void Remove(string path) => file.Change(kept =>
    {
        bool hadParts = kept.Songs.Remove(SongEntries.KeyOf(path));
        bool hadView = kept.Views.Remove(SongEntries.KeyOf(path));
        return hadParts || hadView ? "" : null;
    });

    /// <summary>Gives the score the parts and the chosen view saved under the file's path (a part whose tracks are all gone is left out).</summary>
    public void Load(string path, Score score) => Load(path, score, loadsParts: true);

    /// <summary>Without <paramref name="loadsParts"/> only the chosen view: the song has its parts already.</summary>
    public void Load(string path, Score score, bool loadsParts)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        var kept = file.Read();
        string key = SongEntries.KeyOf(path);
        if (kept.Views.TryGetValue(key, out var view))
        {
            LoadView(view, score);
        }

        if (loadsParts && kept.Songs.TryGetValue(key, out var entries))
        {
            LoadParts(entries, score);
        }
    }

    /// <summary>A kept choice counts only while the file still holds what was chosen.</summary>
    private static void LoadView(View view, Score score)
    {
        if (view.BarsPerLine == (int)score.DefaultSystemsLayout)
        {
            BarsPerLineChoice.SetChosen(score, true);
        }

        if (view.EveryBar && score.Stylesheet.BarNumberDisplay == BarNumberDisplay.AllBars)
        {
            BarNumberChoice.SetChosen(score, true);
        }
    }

    private static void LoadParts(List<Entry> entries, Score score)
    {
        foreach (var entry in entries)
        {
            var tracks = entry.Tracks.Select(index => TrackMarks.Find(score, entry.Names, index)).OfType<Track>().ToList();
            if (tracks.Count > 0 && SongParts.Add(score, entry.Name, out var part).Length == 0)
            {
                part!.Tracks.Clear();
                part.Tracks.AddRange(tracks);
            }
        }
    }

    private static StoreFile? Parse(string json) =>
        JsonSerializer.Deserialize<StoreFile>(json) is { Version: FileVersion, Songs: not null, Views: not null } read ? WithoutEmptyEntries(read) : null;

    private static StoreFile WithoutEmptyEntries(StoreFile read)
    {
        read.Songs = KeptEntries.WholeLists(read.Songs, entry => entry.Name is not null && entry.Tracks is not null);
        read.Views = KeptEntries.Whole(read.Views, view => true);
        return read;
    }

    private static string Format(StoreFile kept) => JsonSerializer.Serialize(kept);

    private sealed class Entry
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("tracks")]
        public List<int> Tracks { get; set; } = [];

        // The names of all tracks at the save; not in the files of earlier versions of the app.
        [JsonPropertyName("names")]
        public List<string>? Names { get; set; }
    }

    private sealed class View
    {
        [JsonPropertyName("barsPerLine")]
        public int BarsPerLine { get; set; }

        [JsonPropertyName("everyBar")]
        public bool EveryBar { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; } = FileVersion;

        [JsonPropertyName("songs")]
        public Dictionary<string, List<Entry>> Songs { get; set; } = [];

        // Not in the files of earlier versions of the app.
        [JsonPropertyName("views")]
        public Dictionary<string, View> Views { get; set; } = [];
    }
}
