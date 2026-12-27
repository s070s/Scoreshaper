using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader passes over a backup that stands before the first note of a bar, so a bar that begins with skipped space and a way back
/// started one bar late. The forwards and backups before that note become one forward. Only the bytes alphaTab reads are changed.
/// </summary>
internal static class MusicXmlLeadingSkipFixer
{
    /// <summary>The same bytes for a file without such a bar.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        var measures = document is null
            ? []
            : Named(document.Descendants(), "measure").Where(measure => SkipsBeforeFirstNote(measure).Exists(skip => skip.Name.LocalName == "backup")).ToList();
        if (measures.Count == 0)
        {
            return fileBytes;
        }

        measures.ForEach(JoinSkips);
        return ToBytes(document!);
    }

    /// <summary>The forwards and backups before the first note of the bar; none for a bar without a note.</summary>
    private static List<XElement> SkipsBeforeFirstNote(XElement measure)
    {
        if (Child(measure, "note") is null)
        {
            return [];
        }

        return measure.Elements().TakeWhile(element => element.Name.LocalName != "note")
            .Where(element => element.Name.LocalName is "forward" or "backup").ToList();
    }

    private static void JoinSkips(XElement measure)
    {
        var skips = SkipsBeforeFirstNote(measure);
        double divisions = 0;
        foreach (var skip in skips)
        {
            double length = Value(skip, "duration");
            // Never before the start of the bar, as the places of the later steps are counted.
            divisions = skip.Name.LocalName == "forward" ? divisions + length : Math.Max(0, divisions - length);
        }

        skips.ForEach(skip => skip.Remove());
        if (divisions > 0)
        {
            var space = measure.Name.Namespace;
            Child(measure, "note")!.AddBeforeSelf(new XElement(space + "forward", new XElement(space + "duration", divisions)));
        }
    }
}
