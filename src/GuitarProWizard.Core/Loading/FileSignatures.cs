using System.IO.Compression;
using System.Text;
using System.Xml;

namespace GuitarProWizard.Core.Loading;

/// <summary>Recognises files by their first bytes, whatever they are called.</summary>
public static class FileSignatures
{
    /// <summary>Guitar Pro 7/8 files are zip archives.</summary>
    public static bool IsZip(byte[] bytes) => StartsWith(bytes, "PK");

    /// <summary>Guitar Pro 3 to 5 (.gp3, .gp4, .gp5): a length byte, then the name and version.</summary>
    public static bool IsOldGuitarPro(byte[] bytes) => bytes.Length > 1 && bytes.AsSpan(1).StartsWith("FICHIER GUITAR PRO "u8);

    /// <summary>Guitar Pro 6 (.gpx) packed container.</summary>
    public static bool IsPackedGpx(byte[] bytes) => StartsWith(bytes, "BCFZ");

    /// <summary>Guitar Pro 6 to 8: a .gpx container or a zip with the song's score.gpif (other formats are zips too).</summary>
    public static bool IsGuitarPro6To8(byte[] bytes) =>
        IsPackedGpx(bytes) || StartsWith(bytes, "BCFS") || (IsZip(bytes) && HasZipEntry(bytes, "Content/score.gpif"));

    /// <summary>Standard MIDI File.</summary>
    public static bool IsMidi(byte[] bytes) => StartsWith(bytes, "MThd");

    /// <summary>The length of the RIFF header (.rmi) that wraps a Standard MIDI File: "RIFF", size, "RMID", "data", size.</summary>
    public const int RiffMidiHeaderLength = 20;

    /// <summary>A Standard MIDI File inside a RIFF wrapper (.rmi).</summary>
    public static bool IsRiffMidi(byte[] bytes) =>
        bytes.Length >= RiffMidiHeaderLength && StartsWith(bytes, "RIFF") && bytes.AsSpan(8, 8).SequenceEqual("RMIDdata"u8);

    /// <summary>A MusicXML song: compressed (.mxl, a zip with its list of contents) or a text whose first element is a score.</summary>
    public static bool IsMusicXml(byte[] bytes) => IsZip(bytes) ? HasZipEntry(bytes, "META-INF/container.xml") : StartsWithScoreElement(bytes);

    private static bool HasZipEntry(byte[] bytes, string entryName)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            return zip.GetEntry(entryName) is not null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static bool StartsWithScoreElement(byte[] bytes)
    {
        // A MusicXML file names a DTD on the web; it is passed over, so nothing outside the file is read.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes), settings);
            return reader.MoveToContent() == XmlNodeType.Element && reader.LocalName is "score-partwise" or "score-timewise";
        }
        catch (XmlException)
        {
            return false;
        }
    }

    public static bool StartsWith(byte[] bytes, string start)
    {
        byte[] startBytes = Encoding.UTF8.GetBytes(start);
        return bytes.Length >= startBytes.Length && bytes.AsSpan(0, startBytes.Length).SequenceEqual(startBytes);
    }
}
