using System.Security.Cryptography;

namespace GuitarProWizard.Core.Library;

/// <summary>The SHA-256 of a file's bytes as text, to know a file again by what is in it.</summary>
public static class FileSum
{
    public static string Of(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>"" when the file cannot be read.</summary>
    public static string OfFile(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }
}
