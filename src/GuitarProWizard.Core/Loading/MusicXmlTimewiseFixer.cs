using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The rare score-timewise form of MusicXML lists all parts bar by bar. alphaTab keeps one counting unit for the file, so each part was measured with the
/// unit of the part read before it. The file is turned into the partwise form, and every later step has to know that form only.
/// </summary>
internal static class MusicXmlTimewiseFixer
{
    /// <summary>The partwise form of a timewise file, as plain XML; the same bytes for every other file.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        if (document?.Root is not { } root || root.Name.LocalName != "score-timewise")
        {
            return fileBytes;
        }

        var ids = Named(root.Descendants(), "score-part").Select(part => part.Attribute("id")?.Value).OfType<string>().ToList();
        if (ids.Count == 0)
        {
            return fileBytes;
        }

        var measures = Named(root.Elements(), "measure").ToList();
        var header = root.Elements().Where(element => element.Name.LocalName != "measure");
        var partwise = new XElement(root.Name.Namespace + "score-partwise", root.Attributes(), header);
        ids.ForEach(id => partwise.Add(PartOf(root.Name.Namespace + "part", id, measures)));
        return ToBytes(new XDocument(partwise));
    }

    /// <summary>One part with all its bars in order; a bar the part is missing in is empty.</summary>
    private static XElement PartOf(XName name, string id, List<XElement> measures)
    {
        var bars = measures.Select(measure => new XElement(
            measure.Name,
            measure.Attributes(),
            Named(measure.Elements(), "part").FirstOrDefault(part => part.Attribute("id")?.Value == id)?.Elements()));
        return new XElement(name, new XAttribute("id", id), bars);
    }
}
