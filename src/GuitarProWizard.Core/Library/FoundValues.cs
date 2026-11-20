using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// The tunings and keys found in the songs, for the drop-downs of the library filters. Each tuning and each key is listed
/// once: tunings in the order found, keys from C/Am up by semitones, shown by the key rule (a major key and its relative
/// minor are one key, major first). A song whose key is unclear adds no key, as it never matches a key filter.
/// </summary>
public sealed class FoundValues
{
    private readonly object gate = new();
    private readonly List<string> tunings = [];
    private readonly SortedSet<int> keyClasses = [];

    public IReadOnlyList<string> Tunings
    {
        get
        {
            lock (gate)
            {
                return [.. tunings.Order(StringComparer.OrdinalIgnoreCase)];
            }
        }
    }

    public IReadOnlyList<string> Keys
    {
        get
        {
            lock (gate)
            {
                return [.. keyClasses.Select(keyClass => KeyNames.UsualKey(keyClass).Text)];
            }
        }
    }

    /// <summary>Adds what one song has; false when it had nothing new.</summary>
    public bool Add(SongFacts facts) => Add(facts.TuningNames, facts.Key.Key);

    /// <summary>Adds the tunings of the guitar and bass tracks and the key of one song, without the rest of its facts (the filters need nothing else).</summary>
    public bool Add(Score score)
    {
        var stringedTracks = score.Tracks.Where(track => !track.IsPercussion && track.Staves.Any(staff => staff.IsStringed));
        return Add(stringedTracks.Select(SongFacts.TuningName).Distinct().ToList(), KeyFinder.Find(score).Key);
    }

    private bool Add(IReadOnlyList<string> tuningNames, MusicalKey? songKey)
    {
        lock (gate)
        {
            bool isNew = false;
            foreach (string name in tuningNames.Select(Pitch.Tunings.MainName))
            {
                if (!tunings.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    tunings.Add(name);
                    isNew = true;
                }
            }

            if (songKey is MusicalKey key)
            {
                isNew |= keyClasses.Add(key.Class);
            }

            return isNew;
        }
    }
}

/// <summary>Reads the tunings and keys of many songs. Reading is slow for a big folder, so it runs in the background and can be cancelled.</summary>
public static class FoundValuesReader
{
    /// <summary>
    /// Reads the songs on as many threads as are good for a window that stays usable. onProgress gets (songs read, songs in all)
    /// after each song. A song that cannot be read is left out. A cancelled token ends the reading with an OperationCanceledException.
    /// </summary>
    public static FoundValues Read(IReadOnlyList<string> files, Action<FoundValues, int, int>? onProgress, CancellationToken cancel)
    {
        var found = new FoundValues();
        int read = 0;
        int threads = Math.Max(1, Environment.ProcessorCount / 2);
        var options = new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = cancel };
        Parallel.ForEach(files, options, file =>
        {
            AddSong(found, file);
            int done = Interlocked.Increment(ref read);
            onProgress?.Invoke(found, done, files.Count);
        });
        return found;
    }

    /// <summary>Opens a song file the way a run does (a MIDI file is converted), so the pages show what Process would see.</summary>
    public static Score OpenSong(string path) =>
        SongProcessor.ReadScore(ScoreReader.ReadSongFile(path), [], out _);

    private static void AddSong(FoundValues found, string file)
    {
        try
        {
            found.Add(OpenSong(file));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // A song that cannot be read has no values to list (the run reports it); the library's own errors are of many kinds.
        }
    }
}
