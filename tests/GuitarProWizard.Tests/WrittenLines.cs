using System.Globalization;
using System.Security.Cryptography;

namespace GuitarProWizard.Tests;

/// <summary>Writes lines of written-files.tsv by hand, in the form a run writes them, for a file that exists now.</summary>
internal static class WrittenLines
{
    public const string FileName = "written-files.tsv";

    public static void Add(string reportFolder, string saveFolder, string file, string songsFolder = "", string song = "", string bars = "")
    {
        byte[] bytes = File.ReadAllBytes(file);
        string[] cells =
        [
            Path.GetRelativePath(saveFolder, file), songsFolder, song,
            File.GetLastWriteTimeUtc(file).ToString("o", CultureInfo.InvariantCulture),
            bytes.Length.ToString(CultureInfo.InvariantCulture), Convert.ToHexString(SHA256.HashData(bytes))[..16], bars,
        ];
        Directory.CreateDirectory(reportFolder);
        File.AppendAllText(Path.Combine(reportFolder, FileName), string.Join('\t', cells) + "\n");
    }
}
