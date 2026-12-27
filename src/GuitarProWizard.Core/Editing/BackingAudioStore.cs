using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The audio file a song plays along with, and how many seconds after bar 1 the file's own start sits (negative: the file's first seconds are left out).</summary>
public sealed record BackingAudioEntry(string Path, double OffsetSeconds);

/// <summary>
/// The audio file the person added to a song (Play menu, Add audio file…), kept per song file as backing-audio.json next to settings.json:
/// <c>{"version":1,"songs":{"C:\\SONGS\\A.GP":{"path":"C:\\MUSIC\\A.MP3","offset":1.5}}}</c>. The song file never holds it (E4-0219), so adding, changing or
/// removing the audio calls <see cref="Save"/> or <see cref="Remove"/> with the song's path and opening that song calls <see cref="Load"/>. A file that cannot be
/// read means no audio; one that cannot be written loses the entry (the song itself is never affected).
/// </summary>
public sealed class BackingAudioStore
{
    /// <summary>
    /// The start the Audio start window offers for the file: its own when it is the one taken off last, else the start of the audio that is added now,
    /// else of the remembered one whose file was not found, else 0.
    /// </summary>
    public static double OfferedStart(BackingAudioEntry? added, BackingAudioEntry? missing, BackingAudioEntry? takenOff, string path)
    {
        if (takenOff is not null && string.Equals(Path.GetFullPath(takenOff.Path), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            return takenOff.OffsetSeconds;
        }

        return added?.OffsetSeconds ?? missing?.OffsetSeconds ?? 0;
    }

    /// <summary>
    /// Whether the audio a window was opened about is still the one in use. A file that was only read again keeps an equal entry; another file or another
    /// start means it was replaced.
    /// </summary>
    public static bool IsSameEntry(BackingAudioEntry? asked, BackingAudioEntry? present) => asked == present;

    /// <summary>A long recording of a whole session can be cut far into it (three hours); it starts at most ten minutes after the song.</summary>
    public const double LowestOffsetSeconds = -10800;

    public const double MostOffsetSeconds = 600;

    private const string FileName = "backing-audio.json";
    private const int FileVersion = 1;

    private readonly KeptFile<Dictionary<string, Entry>> file;

    public BackingAudioStore(string? folder = null) => file = new(folder, FileName, Parse, Format, () => []);

    private static BackingAudioStore? store;

    /// <summary>The one list the window and a run share. Tests give it a folder of their own.</summary>
    public static BackingAudioStore Store
    {
        get => store ??= new BackingAudioStore();
        set => store = value;
    }

    /// <summary>"" when the text is an offset in seconds (a number from -10800 to 600, a comma or a point for the decimals), else the sentence that says what to type.</summary>
    public static string CheckOffset(string text) =>
        TryParseOffset(text, out _) ? "" : $"Type a number of seconds from {LowestOffsetSeconds:0} to {MostOffsetSeconds:0}, for example 0 or 1.5.";

    /// <summary>The offset the text says, in seconds; false for anything that is not a number in range.</summary>
    public static bool TryParseOffset(string text, out double seconds)
    {
        string plain = text.Trim().Replace(',', '.');
        bool isNumber = double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && double.IsFinite(seconds);
        return isNumber && seconds >= LowestOffsetSeconds && seconds <= MostOffsetSeconds;
    }

    /// <summary>The offset as the dialog shows it: "0", "1.5", "-2.25".</summary>
    public static string OffsetText(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>The offset as a sentence part for the Audio row's tooltip: where the file begins, counted from bar 1.</summary>
    public static string StartText(double seconds)
    {
        if (seconds == 0)
        {
            return "Starts at the start of bar 1";
        }

        string side = seconds < 0 ? "before" : "after";
        return $"Starts {OffsetText(Math.Abs(seconds))} s {side} the start of bar 1";
    }

    /// <summary>Remembers the audio file and offset under the song's path (replacing what was there). A song with no path (not saved yet) keeps nothing.</summary>
    public void Save(string songPath, string audioPath, double offsetSeconds)
    {
        if (string.IsNullOrEmpty(songPath) || string.IsNullOrEmpty(audioPath))
        {
            return;
        }

        // A file that cannot be read or written is left as it is; the song itself is not affected.
        file.Change(songs =>
        {
            songs[SongEntries.KeyOf(songPath)] = new Entry { Path = audioPath, Offset = offsetSeconds };
            return "";
        });
    }

    /// <summary>Forgets the song's audio file; nothing is written when it had none.</summary>
    public void Remove(string songPath)
    {
        if (string.IsNullOrEmpty(songPath))
        {
            return;
        }

        SongEntries.Remove(file, songPath);
    }

    /// <summary>
    /// A song was saved: <paramref name="savedPath"/> gets the audio that is in use. Without one, the song's own file keeps its entry (the audio file
    /// may only be missing or still being read), and another file gets the entry of the file the song was opened from, or loses its own.
    /// </summary>
    public void SongSaved(string openedPath, string savedPath, BackingAudioEntry? inUse)
    {
        bool isOwnFile = EditorSongs.IsSameSong(openedPath, savedPath);
        var entry = inUse ?? (isOwnFile ? null : Load(openedPath));
        if (entry is not null)
        {
            Save(savedPath, entry.Path, entry.OffsetSeconds);
            return;
        }

        if (!isOwnFile)
        {
            Remove(savedPath);
        }
    }

    /// <summary>The paths of the songs that have audio.</summary>
    public IEnumerable<string> Paths => file.Read().Keys;

    /// <summary>The song file was renamed: its audio goes with it.</summary>
    public void Rename(string oldPath, string newPath) => SongEntries.Rename(file, oldPath, newPath);

    /// <summary>The songs folder moved: each song keeps its audio, and an audio file that moved with the songs is found at its new place.</summary>
    public void Follow(FolderMove move) => SongEntries.Follow(
        file, move, entry => new Entry { Path = move.NewPathFor(entry.Path) ?? entry.Path, Offset = entry.Offset });

    /// <summary>A copy of the song was moved away: the file that stays takes its audio when it has none. True when the two differ.</summary>
    public bool Carry(string copyPath, string keptPath) => SongEntries.Carry(file, copyPath, keptPath);

    /// <summary>The audio file saved for the song's path, or null when it has none.</summary>
    public BackingAudioEntry? Load(string songPath)
    {
        if (string.IsNullOrEmpty(songPath) || !file.Read().TryGetValue(SongEntries.KeyOf(songPath), out var entry) || string.IsNullOrEmpty(entry.Path))
        {
            return null;
        }

        return new BackingAudioEntry(entry.Path, Math.Clamp(entry.Offset, LowestOffsetSeconds, MostOffsetSeconds));
    }

    private static Dictionary<string, Entry>? Parse(string json) =>
        JsonSerializer.Deserialize<StoreFile>(json) is { Version: FileVersion, Songs: not null } read ? KeptEntries.Whole(read.Songs, entry => entry.Path is not null) : null;

    private static string Format(Dictionary<string, Entry> songs) => JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Songs = songs });

    private sealed class Entry
    {
        [JsonPropertyName("path")]
        public string Path { get; set; } = "";

        [JsonPropertyName("offset")]
        public double Offset { get; set; }
    }

    private sealed class StoreFile
    {
        [JsonPropertyName("version")]
        public int Version { get; set; }

        [JsonPropertyName("songs")]
        public Dictionary<string, Entry>? Songs { get; set; }
    }
}
