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
    private const string WarmUpSong = ". :4 0.6 2.6 3.6 0.6 |";

    /// <summary>
    /// alphaTab fills shared lookup tables on first use and is not thread-safe while doing so; using every part once
    /// here (the runtime runs this only once, on one thread) makes later parallel use safe.
    /// </summary>
    static ScoreReader()
    {
        var settings = new AlphaTab.Settings();
        var importer = new AlphaTexImporter();
        importer.InitFromString(WarmUpSong, settings);
        var score = importer.ReadScore();
        var bytes = AlphaTabBytes.ToArray(new Gp7Exporter().Export(score, settings));
        ScoreLoader.LoadScoreFromBytes(bytes, settings);
        var midiFile = new AlphaTab.Midi.MidiFile { Format = AlphaTab.Midi.MidiFileFormat.MultiTrack };
        new AlphaTab.Midi.MidiFileGenerator(score, settings, new AlphaTab.Midi.AlphaSynthMidiFileHandler(midiFile, true)).Generate();
        midiFile.ToBinary();
    }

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
public sealed class ScoreSource
{
    private readonly Lazy<byte[]> bytes;

    public ScoreSource(byte[] bytes)
    {
        this.bytes = new Lazy<byte[]>(bytes);
    }

    /// <summary>Bytes made on first use (for a snapshot that is often never needed).</summary>
    public ScoreSource(Func<byte[]> makeBytes)
    {
        bytes = new Lazy<byte[]>(makeBytes);
    }

    public byte[] Bytes => bytes.Value;

    /// <summary>Loads a new independent copy and remembers its bytes, so copying it unchanged is a cheap reload.</summary>
    public Score LoadFresh()
    {
        var score = ScoreReader.Load(Bytes);
        ScoreCopier.RememberSourceBytes(score, Bytes);
        return score;
    }

    public static ScoreSource FromScore(Score score) => new(AlphaTabBytes.ExportGuitarPro(score));
}

public static class ScoreCopier
{
    // Scores still equal to the bytes they were loaded from; weak keys so scores can be freed.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Score, byte[]> UnchangedSources = new();

    /// <summary>
    /// Independent copy of a finished score: a reload of its source bytes while unchanged, otherwise an in-memory
    /// Guitar Pro 7 round trip (much slower).
    /// </summary>
    public static Score DeepCopy(Score score)
    {
        if (UnchangedSources.TryGetValue(score, out byte[]? bytes))
        {
            return ScoreReader.Load(bytes);
        }

        return ScoreReader.Load(AlphaTabBytes.ExportGuitarPro(score));
    }

    public static void RememberSourceBytes(Score score, byte[] bytes) => UnchangedSources.AddOrUpdate(score, bytes);

    /// <summary>Call after changing a score loaded with ScoreSource.LoadFresh.</summary>
    public static void ForgetSourceBytes(Score score) => UnchangedSources.Remove(score);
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
