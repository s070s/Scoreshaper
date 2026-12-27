using System.Text.RegularExpressions;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// MusicXML has one text for a section, its rehearsal mark, which alphaTab takes as the letter. A word such as "Chorus" is the name of the section.
/// </summary>
internal static partial class MusicXmlSectionNameFixer
{
    // A letter as the app knows it: one or two letters, a letter with a number, or a number.
    [GeneratedRegex("^(\\p{L}{1,2}|\\p{L}\\d+|\\d+)$")]
    private static partial Regex ShortMark();

    public static void Fix(Score score)
    {
        foreach (var section in score.MasterBars.Select(bar => bar.Section).OfType<Section>())
        {
            string mark = (section.Marker ?? "").Trim();
            if (mark.Length == 0 || !string.IsNullOrWhiteSpace(section.Text) || ShortMark().IsMatch(mark))
            {
                continue;
            }

            section.Text = mark;
            section.Marker = "";
        }
    }
}
