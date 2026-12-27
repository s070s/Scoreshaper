using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Settings;

/// <summary>A song file as a look at the folder saw it: when its size or its date is another, the song is read again.</summary>
public sealed record SongStamp(string Path, long Size, DateTime ChangedUtc)
{
    public static SongStamp Of(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? new SongStamp(path, file.Length, file.LastWriteTimeUtc) : new SongStamp(path, -1, default);
    }
}

/// <summary>
/// The tunings and keys the Library page has read in one songs folder, kept song by song. The next look at the folder opens only the
/// songs that are new, changed or could not be read, and forgets those that are gone.
/// </summary>
public sealed class SongFolderReading
{
    private readonly object gate = new();
    private readonly Dictionary<string, (SongStamp Stamp, FoundValues Values)> songsRead = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> Tunings
    {
        get
        {
            lock (gate)
            {
                var tunings = songsRead.Values.SelectMany(song => song.Values.Tunings).Distinct(StringComparer.OrdinalIgnoreCase);
                return [.. tunings.Order(StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    /// <summary>The keys of the songs, from C/Am up by semitones.</summary>
    public IReadOnlyList<string> Keys
    {
        get
        {
            lock (gate)
            {
                return [.. songsRead.Values.SelectMany(song => song.Values.Keys).Distinct().OrderBy(ClassOf)];
            }
        }
    }

    /// <summary>What one song has; throws when the song cannot be read.</summary>
    public static FoundValues ReadSong(string path)
    {
        var values = new FoundValues();
        values.Add(FoundValuesReader.OpenSong(path));
        return values;
    }

    /// <summary>The songs of the folder that have to be opened: the new ones, the changed ones and those not read so far.</summary>
    public IReadOnlyList<SongStamp> ToRead(IReadOnlyList<SongStamp> songs)
    {
        lock (gate)
        {
            return [.. songs.Where(song => !songsRead.TryGetValue(song.Path, out var kept) || kept.Stamp != song)];
        }
    }

    /// <summary>
    /// Forgets the songs that are gone or changed, then reads those of <see cref="ToRead"/>. onProgress gets (songs tried, songs to try).
    /// Returns how many could not be read; they are not kept, so the next reading tries them again.
    /// </summary>
    public int Read(IReadOnlyList<SongStamp> songs, Func<string, FoundValues> readSong, Action<int, int>? onProgress, CancellationToken cancel)
    {
        KeepOnly(songs);
        var toRead = ToRead(songs);
        int tried = 0;
        int notRead = 0;
        int threads = Math.Max(1, Environment.ProcessorCount / 2);
        var options = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = cancel };
        Parallel.ForEach(toRead, options, song =>
        {
            if (!TryRead(song, readSong))
            {
                Interlocked.Increment(ref notRead);
            }

            int done = Interlocked.Increment(ref tried);
            onProgress?.Invoke(done, toRead.Count);
        });
        return notRead;
    }

    /// <summary>
    /// The one sentence under the lists: in how many of the folder's songs the tunings and keys were found, and why the others are missing.
    /// <paramref name="isOnlyTheFirst"/> says that the folder holds more songs than were looked at.
    /// </summary>
    public static string Sentence(int songs, int onlyInCloud, int notRead, bool isOnlyTheFirst)
    {
        var reasons = new List<string>();
        if (onlyInCloud > 0)
        {
            reasons.Add(onlyInCloud == 1 ? "1 is only in the cloud" : $"{onlyInCloud:N0} are only in the cloud");
        }

        if (notRead > 0)
        {
            reasons.Add($"{notRead:N0} could not be read");
        }

        string all = songs == 1 ? "1 song" : $"{songs:N0} songs";
        if (reasons.Count == 0)
        {
            return isOnlyTheFirst ? $"Tunings and keys of the first {all}." : $"Tunings and keys found in {all}.";
        }

        string whole = isOnlyTheFirst ? $"the first {all}" : all;
        return $"Tunings and keys found in {songs - onlyInCloud - notRead:N0} of {whole}; {string.Join(", ", reasons)}.";
    }

    private static int ClassOf(string key) => KeyNames.TryParseList(key, out List<MusicalKey> keys, out _) && keys.Count > 0 ? keys[0].Class : 0;

    private void KeepOnly(IReadOnlyList<SongStamp> songs)
    {
        var current = songs.ToHashSet();
        lock (gate)
        {
            var gone = songsRead.Where(entry => !current.Contains(entry.Value.Stamp)).Select(entry => entry.Key).ToList();
            gone.ForEach(path => songsRead.Remove(path));
        }
    }

    private bool TryRead(SongStamp song, Func<string, FoundValues> readSong)
    {
        try
        {
            var values = readSong(song.Path);
            lock (gate)
            {
                songsRead[song.Path] = (song, values);
            }

            return true;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // The library's own errors are of many kinds; the sentence under the lists counts the song.
            return false;
        }
    }
}
