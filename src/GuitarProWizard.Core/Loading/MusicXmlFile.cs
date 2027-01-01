using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GuitarProWizard.Core.Loading;

/// <summary>A direction or sound element of a bar, with its place as the notes, backups and forwards before it give it.</summary>
/// <param name="Bar">The bar it stands in, from 0.</param>
/// <param name="Ticks">The place in the bar, 960 ticks for a quarter.</param>
/// <param name="TicksPerDivision">What one of the file's divisions is worth there.</param>
/// <param name="LastStaff">The staff (from 1) of the note before it in the bar, 1 when there is none.</param>
public sealed record MusicXmlDirection(int Bar, double Ticks, double TicksPerDivision, int LastStaff, XElement Element);

/// <summary>The XML of a MusicXML song, read once for all the repairs that look into the file.</summary>
public static class MusicXmlFile
{
    private const double TicksPerQuarter = 960;

    /// <summary>The song's XML, or null when the file is no MusicXML or cannot be read as XML here.</summary>
    public static XDocument? TryRead(byte[] fileBytes)
    {
        if (!FileSignatures.IsMusicXml(fileBytes))
        {
            return null;
        }

        try
        {
            return Read(fileBytes);
        }
        catch (Exception problem) when (problem is XmlException or InvalidDataException or ArgumentException)
        {
            // alphaTab read the file, so it is a song; only the repairs that need the XML are skipped.
            return null;
        }
    }

    /// <summary>
    /// True for a plain MusicXML file without the closing tag of its main element: alphaTab reads a file that stops between two tags without a word.
    /// A cut compressed file fails to open.
    /// </summary>
    public static bool EndsEarly(byte[] fileBytes)
    {
        if (FileSignatures.IsZip(fileBytes) || !FileSignatures.IsMusicXml(fileBytes))
        {
            return false;
        }

        // The text as the import reads it: a byte mark names UTF-16.
        using var reader = new StreamReader(new MemoryStream(MusicXmlTextFixer.Fix(fileBytes)), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = reader.ReadToEnd();
        return !text.Contains("</score-partwise", StringComparison.Ordinal) && !text.Contains("</score-timewise", StringComparison.Ordinal);
    }

    /// <summary>The XML as the bytes of a plain MusicXML file, for a repair that changes the file before alphaTab reads it.</summary>
    public static byte[] ToBytes(XDocument document)
    {
        using var output = new MemoryStream();
        using (var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            document.Save(writer, SaveOptions.DisableFormatting);
        }

        return output.ToArray();
    }

    private static XDocument Read(byte[] fileBytes)
    {
        // A MusicXML file names a DTD on the web; it is passed over, so nothing outside the file is read.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        if (!FileSignatures.IsZip(fileBytes))
        {
            using var reader = XmlReader.Create(new MemoryStream(fileBytes), settings);
            return XDocument.Load(reader);
        }

        using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        using var container = zip.GetEntry(FileSignatures.ContainerEntry)!.Open();
        string? songPath = Named(XDocument.Load(container).Descendants(), "rootfile").FirstOrDefault()?.Attribute("full-path")?.Value;
        var entry = zip.GetEntry(songPath ?? "") ?? throw new InvalidDataException("The compressed MusicXML file names no song.");
        using var song = XmlReader.Create(entry.Open(), settings);
        return XDocument.Load(song);
    }

    public static IEnumerable<XElement> Named(IEnumerable<XElement> elements, string name) => elements.Where(element => element.Name.LocalName == name);

    public static XElement? Child(XElement element, string name) => Named(element.Elements(), name).FirstOrDefault();

    public static double Value(XElement element, string name) =>
        double.TryParse(Child(element, name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;

    /// <summary>The bars of each part, the parts in the order of the part list (the order of the song's tracks). A bar holds the music of one part.</summary>
    public static List<List<XElement>> Parts(XDocument document)
    {
        var root = document.Root!;
        var ids = Named(root.Descendants(), "score-part").Select(part => part.Attribute("id")?.Value);
        if (root.Name.LocalName != "score-timewise")
        {
            return ids.Select(id => Named(PartsWithId(root, id).Take(1).Elements(), "measure").ToList()).ToList();
        }

        var measures = Named(root.Elements(), "measure").ToList();
        return ids.Select(id => measures.Select(measure => PartsWithId(measure, id).FirstOrDefault() ?? new XElement("part")).ToList()).ToList();
    }

    /// <summary>True for a file that ScoreShaper wrote itself.</summary>
    public static bool IsWrittenByApp(XDocument document) => Named(document.Descendants(), "software").Select(software => software.Value.Trim())
        .Any(program => program == Export.MusicXmlWriter.SoftwareName || program.StartsWith(Export.MusicXmlWriter.SoftwareName + " ", StringComparison.Ordinal));

    /// <summary>The furthest place each bar of one part reaches, in ticks; forwards and backups are counted.</summary>
    public static List<double> BarLengths(List<XElement> measures)
    {
        double ticksPerDivision = TicksPerQuarter;
        var lengths = new List<double>();
        foreach (var measure in measures)
        {
            double ticks = 0;
            double furthest = 0;
            foreach (var element in measure.Elements())
            {
                ticksPerDivision = TicksPerDivisionAfter(element, ticksPerDivision);
                ticks = PlaceAfter(element, ticks, ticksPerDivision);
                furthest = Math.Max(furthest, ticks);
            }

            lengths.Add(furthest);
        }

        return lengths;
    }

    private static double TicksPerDivisionAfter(XElement element, double before) =>
        element.Name.LocalName == "attributes" && Value(element, "divisions") is > 0 and var divisions ? TicksPerQuarter / divisions : before;

    private static double PlaceAfter(XElement element, double ticks, double ticksPerDivision) => element.Name.LocalName switch
    {
        "note" => ticks + (LengthOfNote(element) * ticksPerDivision),
        "forward" => ticks + (Value(element, "duration") * ticksPerDivision),
        "backup" => Math.Max(0, ticks - (Value(element, "duration") * ticksPerDivision)),
        _ => ticks,
    };

    private static IEnumerable<XElement> PartsWithId(XElement parent, string? id) =>
        Named(parent.Elements(), "part").Where(part => part.Attribute("id")?.Value == id);

    /// <summary>
    /// The elements that stand straight in the bars of one part, each with its place (a further note of a chord with the chord's place); backups and
    /// forwards are only counted.
    /// </summary>
    public static IEnumerable<MusicXmlDirection> Items(List<XElement> measures)
    {
        double ticksPerDivision = TicksPerQuarter;
        for (int bar = 0; bar < measures.Count; bar++)
        {
            double ticks = 0;
            int lastStaff = 1;
            double chordStart = 0;
            foreach (var element in measures[bar].Elements())
            {
                string name = element.Name.LocalName;
                if (name == "attributes" && Value(element, "divisions") is > 0 and var divisions)
                {
                    ticksPerDivision = TicksPerQuarter / divisions;
                    yield return new MusicXmlDirection(bar, ticks, TicksPerQuarter / divisions, lastStaff, element);
                }
                else if (name == "note")
                {
                    lastStaff = Child(element, "staff") is null ? 1 : (int)Value(element, "staff");
                    chordStart = Child(element, "chord") is null ? ticks : chordStart;
                    yield return new MusicXmlDirection(bar, chordStart, ticksPerDivision, lastStaff, element);
                    ticks += LengthOfNote(element) * ticksPerDivision;
                }
                else if (name == "forward")
                {
                    ticks += Value(element, "duration") * ticksPerDivision;
                }
                else if (name == "backup")
                {
                    ticks = Math.Max(0, ticks - (Value(element, "duration") * ticksPerDivision));
                }
                else
                {
                    yield return new MusicXmlDirection(bar, ticks, ticksPerDivision, lastStaff, element);
                }
            }
        }
    }

    /// <summary>The divisions a note moves on by: a further note of a chord and a grace note stand still.</summary>
    private static double LengthOfNote(XElement note) => Child(note, "chord") is null && Child(note, "grace") is null ? Value(note, "duration") : 0;
}
