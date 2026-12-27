using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace GuitarProWizard.Core.Loading;

/// <summary>Recognises files by their first bytes, whatever they are called.</summary>
public static class FileSignatures
{
    /// <summary>The list of contents of a compressed MusicXML (.mxl) file.</summary>
    public const string ContainerEntry = "META-INF/container.xml";

    /// <summary>A list of contents is a few hundred bytes; a far longer one is not one.</summary>
    public const int LongestContainer = 1024 * 1024;

    // alphaTab passes over whatever stands between the = and the opening quote. NonBacktracking: the time grows only with the length.
    private static readonly Regex FullPath = new("full-path\\s*=[^\"']*(?:\"(?<name>[^\"]*)\"|'(?<name>[^']*)')", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    /// <summary>Guitar Pro 7/8 files are zip archives.</summary>
    public static bool IsZip(byte[] bytes) => StartsWith(bytes, "PK");

    /// <summary>Guitar Pro 3 to 5 (.gp3, .gp4, .gp5): a length byte, then the name and version.</summary>
    public static bool IsOldGuitarPro(byte[] bytes) => bytes.Length > 1 && bytes.AsSpan(1).StartsWith("FICHIER GUITAR PRO "u8);

    /// <summary>
    /// 3, 4 or 5 as the version text at the start of an old Guitar Pro file says ("FICHIER GUITAR PRO v4.06"), else 0. The file name does not
    /// count: some files carry the ending of another version.
    /// </summary>
    public static int OldGuitarProVersion(byte[] bytes)
    {
        // A length byte, the 19 letters of the name, a 'v' or 'L', then the number.
        const int numberPlace = 21;
        return IsOldGuitarPro(bytes) && bytes.Length > numberPlace && char.IsAsciiDigit((char)bytes[numberPlace]) ? bytes[numberPlace] - '0' : 0;
    }

    /// <summary>Guitar Pro 6 (.gpx) packed container.</summary>
    public static bool IsPackedGpx(byte[] bytes) => StartsWith(bytes, "BCFZ");

    /// <summary>Guitar Pro 6 to 8: a .gpx container or a zip with the song's score.gpif (other formats are zips too).</summary>
    public static bool IsGuitarPro6To8(byte[] bytes) =>
        IsPackedGpx(bytes) || StartsWith(bytes, "BCFS") || (IsZip(bytes) && HasZipEntry(bytes, "Content/score.gpif"));

    /// <summary>True for a zip entry that is read as the XML of a song: by its ending, or because container.xml names it.</summary>
    public static bool IsScoreEntry(string entryName, IReadOnlySet<string> namedByContainer) =>
        entryName.EndsWith(".gpif", StringComparison.OrdinalIgnoreCase)
        || entryName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
        || entryName.EndsWith(".musicxml", StringComparison.OrdinalIgnoreCase)
        || namedByContainer.Contains(entryName);

    /// <summary>The entry names a container.xml gives, as written and with signs like &amp;amp; read.</summary>
    public static IEnumerable<string> NamesInContainer(string containerText) =>
        FullPath.Matches(containerText).Select(match => match.Groups["name"].Value).SelectMany(name => new[] { name, WebUtility.HtmlDecode(name) });

    /// <summary>The entries of an open zip that hold a song's XML.</summary>
    public static List<ZipArchiveEntry> ScoreEntries(ZipArchive archive)
    {
        var named = new HashSet<string>(StringComparer.Ordinal);
        if (archive.GetEntry(ContainerEntry) is { Length: <= LongestContainer } container)
        {
            using var reader = new StreamReader(container.Open());
            named.UnionWith(NamesInContainer(reader.ReadToEnd()));
        }

        return archive.Entries.Where(entry => IsScoreEntry(entry.FullName, named)).ToList();
    }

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

    /// <summary>Whether the first bytes are those of a kind of song file that is told by them: a dropped file is then opened, whatever its name.</summary>
    public static bool IsSongStart(byte[] bytes) =>
        IsZip(bytes) || IsPackedGpx(bytes) || StartsWith(bytes, "BCFS") || IsOldGuitarPro(bytes) || IsMidi(bytes) || IsRiffMidi(bytes) || StartsWithTag(bytes);

    private static bool StartsWithTag(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd().TrimStart().StartsWith('<');
    }

    public static bool StartsWith(byte[] bytes, string start)
    {
        byte[] startBytes = Encoding.UTF8.GetBytes(start);
        return bytes.Length >= startBytes.Length && bytes.AsSpan(0, startBytes.Length).SequenceEqual(startBytes);
    }
}
