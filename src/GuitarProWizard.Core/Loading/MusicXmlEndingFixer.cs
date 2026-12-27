using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The first and second endings of a MusicXML song, read from every part of the file. alphaTab sets them again for each part, so a later part without
/// ending marks takes them off the bars the parts share.
/// </summary>
internal static class MusicXmlEndingFixer
{
    public static void Fix(Score score, MusicXmlContent content)
    {
        var endings = new int[score.MasterBars.Count];
        bool hasEndings = false;
        foreach (var part in content.Parts)
        {
            hasEndings |= AddEndings(part.Measures, endings);
        }

        if (!hasEndings)
        {
            return;
        }

        for (int index = 0; index < endings.Length; index++)
        {
            score.MasterBars[index].AlternateEndings = endings[index];
        }
    }

    /// <summary>Adds the endings one part names to those of the bars; false when the part names none.</summary>
    private static bool AddEndings(List<XElement> measures, int[] endings)
    {
        bool hasEndings = false;
        int running = 0;
        for (int index = 0; index < measures.Count && index < endings.Length; index++)
        {
            endings[index] |= running;
            foreach (var ending in MusicXmlFile.Named(measures[index].Elements(), "barline").SelectMany(barline => MusicXmlFile.Named(barline.Elements(), "ending")))
            {
                hasEndings = true;
                int named = BitsOf(ending);
                endings[index] |= named;
                running = ending.Attribute("type")?.Value == "start" ? named : 0;
            }
        }

        return hasEndings;
    }

    /// <summary>A bit for each number of an ending such as "1" or "1, 2".</summary>
    private static int BitsOf(XElement ending)
    {
        int bits = 0;
        foreach (string text in (ending.Attribute("number")?.Value ?? "").Split(','))
        {
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= Export.MusicXmlEndings.HighestEndingBit)
            {
                bits |= 1 << (number - 1);
            }
        }

        return bits;
    }
}
