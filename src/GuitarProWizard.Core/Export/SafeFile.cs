using System.Text;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Writes a file under a temporary name first and then swaps it in, so a crash, a full disk or a power cut while
/// saving never leaves a cut-off file behind: the old file stays, or the new one is complete.
/// </summary>
public static class SafeFile
{
    public const string TemporaryEnding = ".saving";

    public static void WriteAllText(string path, string text, Encoding encoding, bool flushToDisk = true) =>
        WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)], flushToDisk);

    /// <param name="flushToDisk">False only for a save that comes many times in a row (a zoom step, a slider): waiting for the disk is left out.</param>
    public static void WriteAllBytes(string path, byte[] bytes, bool flushToDisk = true)
    {
        string temporaryPath = path + TemporaryEnding;
        try
        {
            Write(temporaryPath, bytes, flushToDisk);
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (UnauthorizedAccessException error)
        {
            TryDelete(temporaryPath);
            throw Denied(path, error);
        }
        catch
        {
            // A failed save must not leave the temporary file behind; the caller still gets the original error.
            TryDelete(temporaryPath);
            throw;
        }
    }

    /// <summary>The same error with a sentence that names the file, for a read-only file or one open in another program.</summary>
    public static UnauthorizedAccessException Denied(string path, Exception inner)
    {
        var denied = new UnauthorizedAccessException($"Access is denied: \"{path}\" cannot be written (it may be read-only or open in another program).", inner);
        denied.Data[Help.ErrorText.PathKey] = path;
        return denied;
    }

    /// <summary>The content is on the disk before the file gets its name, so a power cut just after cannot leave it empty.</summary>
    private static void Write(string path, byte[] bytes, bool flushToDisk)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done; the original error matters more.
        }
    }
}
