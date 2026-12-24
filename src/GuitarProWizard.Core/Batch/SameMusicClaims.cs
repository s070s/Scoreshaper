using System.Collections.Concurrent;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// "Skip same music", decided before a song is written: the songs of a run claim their music one after another. Songs
/// work at the same time and start by size, the biggest first, so a twin that comes later in the song order (see
/// <see cref="SongOrder"/>) is often written first. A song whose music an earlier song already holds is skipped without
/// writing a file. The check after the run settles the rest: a later twin that started first, and an earlier song that
/// then saved nothing.
/// </summary>
public sealed class SameMusicClaims
{
    private readonly ConcurrentDictionary<string, (int Rank, string RelativePath, string SourcePath)> owners = new();

    /// <summary>
    /// Claims the music (its fingerprint) for this song. Returns the earlier song's path in the songs folder when that
    /// song has exactly the same music (confirmed by reading both files again), or null when this song is to be written.
    /// </summary>
    public string? Claim(string fingerprint, int rank, string relativePath, string sourcePath)
    {
        var mine = (rank, relativePath, sourcePath);
        var owner = owners.AddOrUpdate(fingerprint, mine, (_, earlier) => rank < earlier.Rank ? mine : earlier);
        return owner.Rank < rank && LibraryChecks.IsSameMusic(owner.SourcePath, sourcePath) ? owner.RelativePath : null;
    }

    /// <summary>Forgets every claim, before songs are processed again.</summary>
    public void Clear() => owners.Clear();

    /// <summary>Gives the music up again when the song that claimed it saved nothing.</summary>
    public void Release(string fingerprint, string relativePath)
    {
        if (owners.TryGetValue(fingerprint, out var owner) && owner.RelativePath == relativePath)
        {
            owners.TryRemove(fingerprint, out _);
        }
    }
}
