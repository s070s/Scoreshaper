using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 7/8 file gives a bend a start, a middle height held between two places, and an end. Where the middle height is the end height the bend has arrived at the first middle
/// place, and where it is the start height it is held until the second one. alphaTab cuts both middle points while it reads and leaves the start and end where they stand, so the move
/// would run over the whole note. Before alphaTab reads the file, the end or the start gets that middle place. A middle height between start and end is a plain bend, whose middle places
/// mean nothing. A real peak (bend and release) with an end that stands before it gets its end back at the end of the note, or it would never come down.
/// </summary>
internal static class BendPlaceFixer
{
    private const string ScoreEntryName = "Content/score.gpif";
    private const string MiddleValueName = "BendMiddleValue";
    private const string OriginOffsetName = "BendOriginOffset";
    private const string DestinationOffsetName = "BendDestinationOffset";

    // The places of a file are percent of the note.
    private const double NoteEnd = 100;

    /// <summary>The file with the places set, or the same bytes when no bend needs it (and for every file that is not a readable Guitar Pro 7/8 file).</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        if (!FileSignatures.IsZip(fileBytes))
        {
            return fileBytes;
        }

        try
        {
            var score = ReadScore(fileBytes);
            if (score is null || !MoveEnds(score))
            {
                return fileBytes;
            }

            return WithScore(fileBytes, score);
        }
        catch (Exception problem) when (problem is InvalidDataException or XmlException or NotSupportedException)
        {
            // A damaged file is left to alphaTab, which says what is wrong with it.
            return fileBytes;
        }
    }

    /// <summary>The file's score text as XML, or null when it has no bend with a middle (found without parsing).</summary>
    private static XDocument? ReadScore(byte[] fileBytes)
    {
        using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry(ScoreEntryName);
        if (entry is null)
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        string text = reader.ReadToEnd();
        return text.Contains(MiddleValueName, StringComparison.Ordinal) ? XDocument.Parse(text, LoadOptions.PreserveWhitespace) : null;
    }

    /// <summary>Sets the places of every bend that needs it; true when one changed.</summary>
    private static bool MoveEnds(XDocument score)
    {
        bool changed = false;
        foreach (var properties in score.Descendants("Properties"))
        {
            changed |= MoveEnd(properties);
        }

        return changed;
    }

    private static bool MoveEnd(XElement properties)
    {
        if (Value(properties, MiddleValueName) is not { } middle)
        {
            return false;
        }

        double start = Value(properties, "BendOriginValue") ?? 0;
        double end = Value(properties, "BendDestinationValue") ?? 0;
        double startPlace = Value(properties, OriginOffsetName) ?? 0;
        double endPlace = Value(properties, DestinationOffsetName) ?? NoteEnd;
        double? firstMiddlePlace = Value(properties, "BendMiddleOffset1");
        double? secondMiddlePlace = Value(properties, "BendMiddleOffset2");
        if (middle == end && middle != start)
        {
            return firstMiddlePlace > startPlace && firstMiddlePlace < endPlace && Set(properties, DestinationOffsetName, firstMiddlePlace.Value);
        }

        if (middle == start && middle != end)
        {
            return secondMiddlePlace > startPlace && secondMiddlePlace < endPlace && Set(properties, OriginOffsetName, secondMiddlePlace.Value);
        }

        bool isPeak = middle > Math.Max(start, end) || middle < Math.Min(start, end);
        bool endsBeforeThePeak = endPlace < (secondMiddlePlace ?? firstMiddlePlace);
        return isPeak && endsBeforeThePeak && Set(properties, DestinationOffsetName, NoteEnd);
    }

    private static XElement? Property(XElement properties, string name) =>
        properties.Elements("Property").FirstOrDefault(property => (string?)property.Attribute("name") == name);

    private static double? Value(XElement properties, string name) =>
        double.TryParse(Property(properties, name)?.Element("Float")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

    /// <summary>Gives the property this number, adding it when the file left it out; always true.</summary>
    private static bool Set(XElement properties, string name, double value)
    {
        Property(properties, name)?.Remove();
        string number = value.ToString(CultureInfo.InvariantCulture);
        properties.Add(new XElement("Property", new XAttribute("name", name), new XElement("Float", number)));
        return true;
    }

    /// <summary>The file packed again with the changed score; stored without compression, which alphaTab reads for every file.</summary>
    private static byte[] WithScore(byte[] fileBytes, XDocument score)
    {
        using var input = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var packed = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                using var to = packed.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                if (entry.FullName == ScoreEntryName)
                {
                    using var writer = new StreamWriter(to, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    score.Save(writer, SaveOptions.DisableFormatting);
                    continue;
                }

                using var from = entry.Open();
                from.CopyTo(to);
            }
        }

        return output.ToArray();
    }
}
