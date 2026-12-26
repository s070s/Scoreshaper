using System.Globalization;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The app keeps the sounding key in every bar, but alphaTab's writer takes the first track's key for a written one and moves it. When that track has a
/// written pitch, the keys of the bars are put into score.gpif as the song has them. Only the file is changed: the song is read, never written.
/// </summary>
internal static partial class GpifConcertKeys
{
    public static string Write(string xml, Score score)
    {
        var firstStaff = score.Tracks[0].Staves[0];
        if (firstStaff.IsPercussion || (int)firstStaff.DisplayTranspositionPitch % MusicLimits.SemitonesPerOctave == 0)
        {
            return xml;
        }

        int index = 0;

        // The file has one MasterBar element for each bar of the song, in the same order.
        return MasterBarElement().Replace(xml, element =>
        {
            string key = ((int)firstStaff.Bars[index++].KeySignature).ToString(CultureInfo.InvariantCulture);
            return AccidentalCount().Replace(element.Value, count => count.Groups["open"].Value + key);
        });
    }

    [GeneratedRegex("<MasterBar>.*?</MasterBar>", RegexOptions.Singleline)]
    private static partial Regex MasterBarElement();

    [GeneratedRegex("(?<open><AccidentalCount>)-?[0-9]+")]
    private static partial Regex AccidentalCount();
}
