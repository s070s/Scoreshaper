using System.IO.Compression;
using AlphaTab;
using AlphaTab.Core.EcmaScript;
using AlphaTab.Exporter;
using AlphaTab.Importer;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>Loads scores with alphaTab. A fresh deep copy = loading the bytes again.</summary>
public static class ScoreReader
{
    private static readonly byte[] ZipSignature = [(byte)'P', (byte)'K'];

    /// <summary>New alphaTab settings per call, so parallel files never share state.</summary>
    public static AlphaTab.Settings CreateAlphaTabSettings() => new();

    public static Score Load(byte[] bytes)
    {
        try
        {
            return ScoreLoader.LoadScoreFromBytes(bytes, CreateAlphaTabSettings());
        }
        catch (Exception firstError) when (IsZip(bytes))
        {
            // alphaTab's own unzip fails on some Guitar Pro 7/8 files; retry with the archive stored uncompressed.
            byte[] repacked;
            try
            {
                repacked = RepackUncompressed(bytes);
            }
            catch (InvalidDataException)
            {
                throw firstError;
            }

            return ScoreLoader.LoadScoreFromBytes(repacked, CreateAlphaTabSettings());
        }
    }

    public static Score LoadFile(string path) => Load(File.ReadAllBytes(path));

    private static bool IsZip(byte[] bytes) =>
        bytes.Length > 2 && bytes[0] == ZipSignature[0] && bytes[1] == ZipSignature[1];

    private static byte[] RepackUncompressed(byte[] bytes)
    {
        using var input = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var repacked = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var newEntry = repacked.CreateEntry(entry.FullName, CompressionLevel.NoCompression);
                using var from = entry.Open();
                using var to = newEntry.Open();
                from.CopyTo(to);
            }
        }

        return output.ToArray();
    }
}

/// <summary>Source bytes of a song (original file, or a Guitar Pro 7 snapshot after changes).</summary>
public sealed class ScoreSource(byte[] bytes)
{
    public byte[] Bytes { get; } = bytes;

    public Score LoadFresh() => ScoreReader.Load(Bytes);

    public static ScoreSource FromScore(Score score) => new(AlphaTabBytes.ExportGuitarPro(score));
}

public static class ScoreCopier
{
    /// <summary>Independent copy of a finished score (via an in-memory Guitar Pro 7 round trip).</summary>
    public static Score DeepCopy(Score score) => ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(score));
}

public static class AlphaTabBytes
{
    public static byte[] ToArray(Uint8Array array)
    {
        var bytes = new byte[(int)array.Length];
        Array.Copy(array.Buffer.Raw, (int)array.ByteOffset, bytes, 0, bytes.Length);
        return bytes;
    }

    public static byte[] ExportGuitarPro(Score score) =>
        ToArray(new Gp7Exporter().Export(score, ScoreReader.CreateAlphaTabSettings()));
}
