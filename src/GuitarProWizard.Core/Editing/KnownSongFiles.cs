using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Core.Editing;

/// <summary>What reading a song file told: whether it is there and how many notes of it are still to check.</summary>
public sealed record SongFileFacts(bool Exists, int ToCheck)
{
    public static SongFileFacts Read(string path) => File.Exists(path) ? new SongFileFacts(true, AudioCheckFile.CountToCheck(path)) : new SongFileFacts(false, 0);
}

/// <summary>The remembered answers about the song files of the files panel, so a file is read once per look and not once per key typed.</summary>
public sealed class KnownSongFiles
{
    private readonly Dictionary<string, SongFileFacts> answers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The remembered answer; a song that was never looked at, or was forgotten, is read now.</summary>
    public SongFileFacts Know(string path)
    {
        if (!answers.TryGetValue(path, out var known))
        {
            known = SongFileFacts.Read(path);
            answers[path] = known;
        }

        return known;
    }

    /// <summary>The answer for the song is out of date: the next question reads the file again.</summary>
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
