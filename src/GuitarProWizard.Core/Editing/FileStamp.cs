using System.Security.Cryptography;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What a song's file looked like when it was read or written: its size, its last change and a hash of its bytes. It tells whether another
/// program or computer saved the file since.
/// </summary>
public sealed record FileStamp(long Length, DateTime LastWriteUtc, string Hash)
{
    public static FileStamp Of(byte[] bytes, DateTime lastWriteUtc) => new(bytes.Length, lastWriteUtc, HashOf(bytes));

    /// <summary>The stamp of the file as it is now; null when it cannot be read.</summary>
    public static FileStamp? Of(string path)
    {
        try
        {
            var lastWrite = File.GetLastWriteTimeUtc(path);
            return Of(File.ReadAllBytes(path), lastWrite);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// True when the file holds other content than this stamp; one that cannot be read counts as changed. The content is only compared when
    /// size or time differ, and a time alone can be touched by a sync program.
    /// </summary>
    public bool IsChanged(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (file.Length == Length && file.LastWriteTimeUtc == LastWriteUtc)
            {
                return false;
            }

            return file.Length != Length || HashOf(File.ReadAllBytes(path)) != Hash;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
