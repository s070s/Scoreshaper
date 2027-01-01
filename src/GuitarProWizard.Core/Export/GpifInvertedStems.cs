using System.Globalization;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab reads the sign of a stem that was turned over in Guitar Pro but does not write it. It is put back into score.gpif here.
/// Only the file is changed: the song is read, never written.
/// </summary>
internal static partial class GpifInvertedStems
{
    private const string Sign = "<XProperty id=\"1124204545\"><Int>1</Int></XProperty>";
    private const string ListStart = "<XProperties>";
    private const string ListEnd = "</XProperties>";

    [GeneratedRegex("<Beat id=\"(?<id>[0-9]+)\">.*?</Beat>", RegexOptions.Singleline)]
    private static partial Regex BeatElement();

    [GeneratedRegex("<XProperties\\s*/>")]
    private static partial Regex EmptyList();

    public static string Write(string xml, Score score)
    {
        var turned = ScoreFacts.AllBeats(score).Where(beat => beat.InvertBeamDirection).Select(beat => (int)beat.Id).ToHashSet();
        if (turned.Count == 0)
        {
            return xml;
        }

        return BeatElement().Replace(xml, beat => turned.Contains(int.Parse(beat.Groups["id"].Value, CultureInfo.InvariantCulture))
            ? WithSign(beat.Value)
            : beat.Value);
    }

    private static string WithSign(string beat)
    {
        int listEnd = beat.LastIndexOf(ListEnd, StringComparison.Ordinal);
        if (listEnd >= 0)
        {
            return beat.Insert(listEnd, Sign);
        }

        string list = $"{ListStart}{Sign}{ListEnd}";
        return EmptyList().IsMatch(beat)
            ? EmptyList().Replace(beat, list, 1)
            : beat.Insert(beat.Length - "</Beat>".Length, list);
    }
}
