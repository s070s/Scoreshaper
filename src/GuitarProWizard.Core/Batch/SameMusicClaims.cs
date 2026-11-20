using System.Collections.Concurrent;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// "Skip same music", decided before a song is written: the songs of a run claim their music one after another (songs
/// work at the same time, so the order is only roughly the path order). A song whose music an earlier song (by path)
/// already holds is skipped without writing a file. The check after the run settles the rare song that started
/// before its earlier twin.
/// </summary>
public sealed class SameMusicClaims
{
    private readonly ConcurrentDictionary<string, (string RelativePath, string SourcePath)> owners = new();
    private HashSet<string> exactCopies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The songs that are exact copies of another: they never come before their original.</summary>
    public void SetExactCopies(IEnumerable<string> relativePaths) =>
        exactCopies = new HashSet<string>(relativePaths, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Claims the music (its fingerprint) for this song. Returns the earlier song's path in the songs folder when that
    /// song has exactly the same music (confirmed by reading both files again), or null when this song is to be written.
    /// </summary>
    public string? Claim(string fingerprint, string relativePath, string sourcePath)
    {
        var mine = (relativePath, sourcePath);
        var owner = owners.AddOrUpdate(fingerprint, mine, (_, earlier) => IsBefore(relativePath, earlier.RelativePath) ? mine : earlier);
        bool ownerIsEarlier = IsBefore(owner.RelativePath, relativePath);
        return ownerIsEarlier && LibraryChecks.IsSameMusic(owner.SourcePath, sourcePath) ? owner.RelativePath : null;
    }

    private bool IsBefore(string first, string second)
    {
        bool firstIsCopy = exactCopies.Contains(first);
        if (firstIsCopy != exactCopies.Contains(second))
        {
            return !firstIsCopy;
        }

        return string.Compare(first, second, StringComparison.OrdinalIgnoreCase) < 0;
    }
}
