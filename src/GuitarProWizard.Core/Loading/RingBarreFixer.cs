using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Guitar Pro 6 to 8 name the finger "Ring", which alphaTab does not know, so a barre played with the ring finger is lost. Read from the file's own
/// text: the ring finger on two or more strings of one fret is a barre there.
/// </summary>
internal static class RingBarreFixer
{
    private const string RingFinger = "Ring";

    public static void Fix(Score score, string? scoreText)
    {
        if (scoreText is null || !scoreText.Contains(RingFinger, StringComparison.Ordinal)
            || GpifPlayingTimesFixer.RootOf(scoreText) is not { } root)
        {
            return;
        }

        var trackIds = (root.Element("MasterTrack")?.Element("Tracks")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tracks = (root.Element("Tracks")?.Elements("Track") ?? []).ToLookup(track => (string?)track.Attribute("id") ?? "");
        for (int index = 0; index < trackIds.Length && index < score.Tracks.Count; index++)
        {
            if (tracks[trackIds[index]].LastOrDefault() is { } element)
            {
                FixTrack(score.Tracks[index], element);
            }
        }
    }

    // A file keeps the chords of a track for all its staves, or for each staff.
    private static void FixTrack(Track track, XElement element)
    {
        var staffElements = (element.Element("Staves")?.Elements("Staff") ?? []).ToList();
        for (int index = 0; index < track.Staves.Count; index++)
        {
            var items = (element.Element("Properties")?.Descendants("Item") ?? []).ToList();
            if (index < staffElements.Count)
            {
                items.AddRange(staffElements[index].Descendants("Item"));
            }

            items.ForEach(item => AddBarres(track.Staves[index], item));
        }
    }

    private static void AddBarres(Staff staff, XElement item)
    {
        string id = (string?)item.Attribute("id") ?? "";
        if (item.Element("Diagram") is not { } diagram || !staff.HasChord(id))
        {
            return;
        }

        var barres = staff.GetChord(id)!.BarreFrets;
        int baseFret = NumberOf(diagram.Attribute("baseFret"));
        var ringFrets = diagram.Descendants("Position")
            .Where(position => (string?)position.Attribute("finger") == RingFinger)
            .GroupBy(position => NumberOf(position.Attribute("fret")))
            .Where(strings => strings.Count() > 1);
        foreach (var strings in ringFrets)
        {
            double fret = baseFret + strings.Key;
            if (!barres.Contains(fret))
            {
                barres.Add(fret);
            }
        }
    }

    private static int NumberOf(XAttribute? attribute) =>
        int.TryParse(attribute?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0;
}
