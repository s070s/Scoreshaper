namespace GuitarProWizard.Core.Settings;

/// <summary>
/// What the Start page last saw of the songs folder and the save folder. A drive can be connected or a folder deleted outside the app,
/// so the page looks again and asks here whether anything has to be checked.
/// </summary>
public sealed class SeenFolders(TimeProvider? clock = null)
{
    private static readonly TimeSpan ShortestTimeBetweenCounts = TimeSpan.FromSeconds(5);

    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private (bool SongsFolderExists, bool SaveFolderExists)? seen;
    private DateTimeOffset? countedAt;

    /// <summary>Remembers what the last check of the settings saw.</summary>
    public void Saw(bool songsFolderExists, bool saveFolderExists) => seen = (songsFolderExists, saveFolderExists);

    /// <summary>True when a folder came or went since the last look; the new answer is remembered.</summary>
    public bool HasChanged(bool songsFolderExists, bool saveFolderExists)
    {
        bool hasChanged = seen != (songsFolderExists, saveFolderExists);
        Saw(songsFolderExists, saveFolderExists);
        return hasChanged;
    }

    /// <summary>Songs can be copied into a folder without any other change, so they are counted again, but not more often than every 5 seconds.</summary>
    public bool MayCountAgain()
    {
        DateTimeOffset now = time.GetUtcNow();
        if (countedAt is { } last && now - last < ShortestTimeBetweenCounts)
        {
            return false;
        }

        countedAt = now;
        return true;
    }
}
