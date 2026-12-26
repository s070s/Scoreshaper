using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab takes the middle points of a bend or whammy bar curve out when their height lies between the start and the end height, so a move in two steps
/// becomes one straight move. This counts, in a Guitar Pro 7/8 file, those whose middle lies a quarter tone or more off that straight line, to say so.
/// </summary>
public static class SimplifiedCurves
{
    private const string ScoreEntryName = "Content/score.gpif";
    private const double QuarterTone = 25; // in the numbers of the file
    private const double NoteEnd = 100; // places are percent of the note
    private const double HalfWay = 50;

    /// <summary>The sentence for the person, or "" when no curve loses its shape (and for every file that is not a readable Guitar Pro 7/8 file).</summary>
    public static string Sentence(byte[] fileBytes)
    {
        if (!FileSignatures.IsZip(fileBytes))
        {
            return "";
        }

        try
        {
            var score = ReadScore(fileBytes);
            return score is null ? "" : SentenceOf(Count(score, "Bend"), Count(score, "WhammyBar"));
        }
        catch (Exception problem) when (problem is InvalidDataException or XmlException or NotSupportedException)
        {
            return "";
        }
    }

    private static XDocument? ReadScore(byte[] fileBytes)
    {
        using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry(ScoreEntryName);
        if (entry is null)
        {
            return null;
        }

        using var stream = entry.Open();
        return XDocument.Load(stream);
    }

    /// <param name="kind">The start of the property names: "Bend" or "WhammyBar".</param>
    private static int Count(XDocument score, string kind) => score.Descendants("Properties").Count(properties => LosesShape(properties, kind));

    private static bool LosesShape(XElement properties, string kind)
    {
        if (Value(properties, kind + "MiddleValue") is not { } middle)
        {
            return false;
        }

        double start = Value(properties, kind + "OriginValue") ?? 0;
        double end = Value(properties, kind + "DestinationValue") ?? 0;
        // A middle that is a peak, or at the start's or end's height, keeps its shape.
        if (middle <= Math.Min(start, end) || middle >= Math.Max(start, end))
        {
            return false;
        }

        double startPlace = Value(properties, kind + "OriginOffset") ?? 0;
        double endPlace = Value(properties, kind + "DestinationOffset") ?? NoteEnd;
        double firstPlace = Value(properties, kind + "MiddleOffset1") ?? HalfWay;
        double secondPlace = Value(properties, kind + "MiddleOffset2") ?? firstPlace;
        return new[] { firstPlace, secondPlace }.Any(place => Math.Abs(middle - OnLine(place, startPlace, start, endPlace, end)) >= QuarterTone);
    }

    private static double OnLine(double place, double startPlace, double start, double endPlace, double end)
    {
        if (endPlace <= startPlace)
        {
            return start;
        }

        double share = Math.Clamp((place - startPlace) / (endPlace - startPlace), 0, 1);
        return start + ((end - start) * share);
    }

    private static double? Value(XElement properties, string name)
    {
        var property = properties.Elements("Property").FirstOrDefault(found => (string?)found.Attribute("name") == name);
        return double.TryParse(property?.Element("Float")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
    }

    private static string SentenceOf(int bends, int whammyMoves)
    {
        var parts = new List<string>();
        if (bends > 0)
        {
            parts.Add(bends == 1 ? "1 bend" : $"{bends} bends");
        }

        if (whammyMoves > 0)
        {
            parts.Add(whammyMoves == 1 ? "1 whammy bar move" : $"{whammyMoves} whammy bar moves");
        }

        if (parts.Count == 0)
        {
            return "";
        }

        string ending = bends + whammyMoves == 1 ? "is played and saved without its middle points." : "are played and saved without their middle points.";
        return $"{string.Join(" and ", parts)} of this song {ending}";
    }
}
