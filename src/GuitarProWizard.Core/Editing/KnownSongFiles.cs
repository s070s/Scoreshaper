using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>What reading a song file told: whether it is there and how many notes of it are still to check.</summary>
public sealed record SongFileFacts(bool Exists, int ToCheck)
{
    /// <summary>A file that is only in the cloud is not opened: reading it would download it. It gets its number once it was opened.</summary>
    public static SongFileFacts Read(string path)
    {
        if (!File.Exists(path))
        {
            return new SongFileFacts(false, 0);
        }

        return new SongFileFacts(true, SourceScanner.IsOnlyInTheCloud(path) ? 0 : AudioCheckFile.CountToCheck(path));
    }
}

/// <summary>The remembered answers about the song files of the files panel, so a file is read once per look and not once per key typed.</summary>
public sealed class KnownSongFiles
{
    private readonly Dictionary<string, SongFileFacts> answers = new(StringComparer.OrdinalIgnoreCase);

    private static readonly SongFileFacts NotReadYet = new(true, 0);

    /// <summary>The remembered answer, without reading: a song that was not looked at yet counts as there and has no number.</summary>
    public SongFileFacts Know(string path) => answers.GetValueOrDefault(path, NotReadYet);

    /// <summary>Reads the songs' files (off the window's thread: a drive can be slow).</summary>
    public static Dictionary<string, SongFileFacts> ReadAll(IEnumerable<string> paths)
    {
        var read = new Dictionary<string, SongFileFacts>();
        foreach (string path in paths)
        {
            read[path] = SongFileFacts.Read(path);
        }

        return read;
    }

    /// <summary>Keeps the answer of a song that was read on its own.</summary>
    public void Remember(string path, SongFileFacts facts) => answers[path] = facts;

    /// <summary>The answer for the song is out of date.</summary>
    public void Forget(string path) => answers.Remove(path);

    /// <summary>True when the last look found no file there.</summary>
    public bool WasMissing(string path) => answers.TryGetValue(path, out var known) && !known.Exists;

    /// <summary>A new look at the folders replaces everything that was remembered.</summary>
    public void Replace(IReadOnlyDictionary<string, SongFileFacts> read)
    {
        answers.Clear();
        foreach (var (path, facts) in read)
        {
            answers[path] = facts;
        }
    }
}
