using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GuitarProWizard.Core.Export;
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
    public const double MostOffsetSeconds = 600;

    private const string FileName = "backing-audio.json";
    private const int FileVersion = 1;

    private readonly string folder;

    public BackingAudioStore(string? folder = null) =>
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);

    /// <summary>"" when the text is an offset in seconds (a number from -600 to 600, a comma or a point for the decimals), else the sentence that says what to type.</summary>
    public static string CheckOffset(string text) =>
        TryParseOffset(text, out _) ? "" : $"Type a number of seconds from -{MostOffsetSeconds:0} to {MostOffsetSeconds:0}, for example 0 or 1.5.";

    /// <summary>The offset the text says, in seconds; false for anything that is not a number in range.</summary>
    public static bool TryParseOffset(string text, out double seconds)
    {
        string plain = text.Trim().Replace(',', '.');
        bool isNumber = double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) && double.IsFinite(seconds);
        return isNumber && Math.Abs(seconds) <= MostOffsetSeconds;
    }

    /// <summary>The offset as the dialog shows it: "0", "1.5", "-2.25".</summary>
    public static string OffsetText(double seconds) => seconds.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Remembers the audio file and offset under the song's path (replacing what was there). A song with no path (not saved yet) keeps nothing.</summary>
    public void Save(string songPath, string audioPath, double offsetSeconds)
    {
        if (string.IsNullOrEmpty(songPath) || string.IsNullOrEmpty(audioPath))
        {
            return;
        }

        var songs = Read();
        songs[KeyOf(songPath)] = new Entry { Path = audioPath, Offset = offsetSeconds };
        Write(songs);
    }

    /// <summary>Forgets the song's audio file; nothing is written when it had none.</summary>
    public void Remove(string songPath)
    {
        if (string.IsNullOrEmpty(songPath))
        {
            return;
        }

        var songs = Read();
        if (songs.Remove(KeyOf(songPath)))
        {
            Write(songs);
        }
    }

    /// <summary>The audio file saved for the song's path, or null when it has none.</summary>
    public BackingAudioEntry? Load(string songPath)
    {
        if (string.IsNullOrEmpty(songPath) || !Read().TryGetValue(KeyOf(songPath), out var entry) || string.IsNullOrEmpty(entry.Path))
        {
            return null;
        }

        return new BackingAudioEntry(entry.Path, Math.Clamp(entry.Offset, -MostOffsetSeconds, MostOffsetSeconds));
    }

    private static string KeyOf(string path) => Path.GetFullPath(path).ToUpperInvariant();

    private Dictionary<string, Entry> Read()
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

    private void Write(Dictionary<string, Entry> songs)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string json = JsonSerializer.Serialize(new StoreFile { Version = FileVersion, Songs = songs });
            SafeFile.WriteAllText(Path.Combine(folder, FileName), json, new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The audio of this change is forgotten at the next start; the song itself is not affected.
            return;
        }
    }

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
