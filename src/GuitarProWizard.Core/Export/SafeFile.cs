using System.Text;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Writes a file under a temporary name first and then swaps it in, so a crash, a full disk or a power cut while
/// saving never leaves a cut-off file behind: the old file stays, or the new one is complete.
/// </summary>
public static class SafeFile
{
    public const string TemporaryEnding = ".saving";

    public static void WriteAllText(string path, string text, Encoding encoding) =>
        WriteAllBytes(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);

    public static void WriteAllBytes(string path, byte[] bytes)
    {
        string temporaryPath = path + TemporaryEnding;
        try
        {
            File.WriteAllBytes(temporaryPath, bytes);
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch
        {
            // A failed save must not leave the temporary file behind; the caller still gets the original error.
            TryDelete(temporaryPath);
            throw;
        }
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
