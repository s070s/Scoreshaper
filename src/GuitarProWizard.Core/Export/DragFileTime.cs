namespace GuitarProWizard.Core.Export;

/// <summary>
/// Ties a drag file to what it was made from: it gets the write time of its source, and only a file with that very time is used again.
/// "Not older" would not do: the PC's clock can fall back, and an older version of a part can be put back with its old date.
/// </summary>
internal static class DragFileTime
{
    // USB sticks keep write times only to two seconds.
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(2);

    public static bool IsMadeFrom(string target, DateTime sourceWrittenUtc) =>
        File.Exists(target) && (File.GetLastWriteTimeUtc(target) - sourceWrittenUtc).Duration() <= Tolerance;

    public static void Tie(string target, DateTime sourceWrittenUtc)
    {
        try
        {
            File.SetLastWriteTimeUtc(target, sourceWrittenUtc);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Some network drives refuse it. The drag still works; the file is only made again next time.
        }
    }
}
