using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML says in an element of its own whether a syllable goes on, which alphaTab does not read. Here a syllable that goes on ends with a hyphen,
/// so before the file is read each such syllable gets one.
/// </summary>
public static class MusicXmlLyricFixer
{
    private const string Hyphen = "-";

    /// <summary>The same bytes for a file without a syllable that goes on.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        if (document is null)
        {
            return fileBytes;
        }

        int added = document.Descendants().Where(element => element.Name.LocalName == "lyric").Count(AddHyphen);
        return added == 0 ? fileBytes : ToBytes(document);
    }

    /// <summary>Puts the hyphen behind the last syllable of the note when its word goes on; true when it did.</summary>
    private static bool AddHyphen(XElement lyric)
    {
        // Of two syllables under one note the last one says how the word goes on.
        string syllabic = Named(lyric.Elements(), "syllabic").LastOrDefault()?.Value.Trim() ?? "";
        var text = Named(lyric.Elements(), "text").LastOrDefault();
        bool goesOn = syllabic is "begin" or "middle";
        if (!goesOn || text is null || text.Value.Length == 0 || text.Value.EndsWith(Hyphen, StringComparison.Ordinal))
        {
            return false;
        }

        text.Value += Hyphen;
        return true;
    }
}
