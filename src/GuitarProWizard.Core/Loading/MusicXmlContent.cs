using System.Xml.Linq;

namespace GuitarProWizard.Core.Loading;

/// <summary>One part of a MusicXML song: its bars, and every element that stands straight in them with its place, in reading order.</summary>
public sealed record MusicXmlSourcePart(List<XElement> Measures, List<MusicXmlDirection> Items)
{
    public IEnumerable<MusicXmlDirection> Directions => Items.Where(item => item.Element.Name.LocalName is "direction" or "sound");
}

/// <summary>The XML of a MusicXML song taken apart once, for the repairs after alphaTab has read it. The parts are in the order of the song's tracks.</summary>
public sealed record MusicXmlContent(XDocument Document, List<MusicXmlSourcePart> Parts)
{
    /// <summary>The content of the song, or null when the file is no MusicXML or cannot be read as XML here.</summary>
    public static MusicXmlContent? TryRead(byte[] fileBytes)
    {
        var document = MusicXmlFile.TryRead(fileBytes);
        if (document is null)
        {
            return null;
        }

        var parts = MusicXmlFile.Parts(document).Select(measures => new MusicXmlSourcePart(measures, MusicXmlFile.Items(measures).ToList())).ToList();
        return new MusicXmlContent(document, parts);
    }
}
