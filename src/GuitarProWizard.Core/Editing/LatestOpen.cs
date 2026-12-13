namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Tells which of several song openings is the newest. A song is read on a background thread; when the musician starts a second opening
/// before the first one is done, the first one's result is stale and must be thrown away, never shown on top of the newer one.
/// </summary>
public sealed class LatestOpen
{
    private int newest;

    /// <summary>Starts an opening; every earlier opening is stale from now on. Returns the number to ask <see cref="IsLatest"/> with.</summary>
    public int Begin() => Interlocked.Increment(ref newest);

    /// <summary>True while no newer opening was started since <paramref name="ticket"/> was given out.</summary>
    public bool IsLatest(int ticket) => Volatile.Read(ref newest) == ticket;

    /// <summary>Makes every opening that is still running stale (the Editor is closing or a new song was made).</summary>
    public void DropAll() => Interlocked.Increment(ref newest);
}
