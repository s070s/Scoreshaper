using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's reader for Guitar Pro 6 to 8 passes over the time of an arpeggio, so all its strings would sound at once, and gives every trill the same
/// speed. Both are read from the score text. The planned own reader has to differ from alphaTab here on purpose.
/// </summary>
internal static class GpifPlayingTimesFixer
{
    private const string NoneId = "-1";

    public static void Fix(Score score, string? scoreText)
    {
        if (scoreText is null)
        {
            return;
        }

        bool hasTimes = scoreText.Contains(GpifPlayingTimes.ArpeggioTimeId, StringComparison.Ordinal)
            || scoreText.Contains(GpifPlayingTimes.TrillSpeedId, StringComparison.Ordinal);
        if (hasTimes && RootOf(scoreText) is { } root)
        {
            ReadTimes(score, root);
        }

        GiveArpeggiosTheUsualTime(score);
    }

    /// <summary>An arpeggio without a time of its own gets the usual one, or its strings would sound at once.</summary>
    internal static void GiveArpeggiosTheUsualTime(Score score)
    {
        foreach (var beat in ScoreFacts.AllBeats(score).Where(beat => IsArpeggio(beat) && beat.BrushDuration <= 0))
        {
            beat.BrushDuration = StrumSettings.MediumTicks;
        }
    }

    private static bool IsArpeggio(Beat beat) => beat.BrushType is BrushType.ArpeggioUp or BrushType.ArpeggioDown;

    internal static XElement? RootOf(string scoreText)
    {
        try
        {
            return XDocument.Parse(scoreText).Root;
        }
        catch (XmlException)
        {
            // alphaTab read the file, so it is a song; only this repair is skipped.
            return null;
        }
    }

    private static void ReadTimes(Score score, XElement root)
    {
        var notes = ById(root, "Notes", "Note");
        foreach (var (beat, element) in BeatsOf(score, root))
        {
            if (IsArpeggio(beat) && PropertyOf(element, GpifPlayingTimes.ArpeggioTimeId) is { } time)
            {
                beat.BrushDuration = time;
            }

            ReadTrills(beat, element, notes);
        }
    }

    /// <summary>Every beat of the song with its element in the score text, by the file's own chain as alphaTab walks it: master bar, bar of each staff, voice, beat.</summary>
    internal static IEnumerable<(Beat Beat, XElement Element)> BeatsOf(Score score, XElement root)
    {
        var bars = ById(root, "Bars", "Bar");
        var voices = ById(root, "Voices", "Voice");
        var beats = ById(root, "Beats", "Beat");
        var staves = score.Tracks.SelectMany(track => track.Staves).ToList();
        var masterBars = root.Element("MasterBars")?.Elements("MasterBar").ToList() ?? [];
        for (int barIndex = 0; barIndex < masterBars.Count; barIndex++)
        {
            var barIds = IdsOf(masterBars[barIndex], "Bars").Where(id => id != NoneId);
            foreach (var (staff, barId) in staves.Zip(barIds))
            {
                if (barIndex < staff.Bars.Count && bars.TryGetValue(barId, out var bar))
                {
                    foreach (var pair in BeatsOfBar(staff.Bars[barIndex], bar, voices, beats))
                    {
                        yield return pair;
                    }
                }
            }
        }
    }

    private static IEnumerable<(Beat Beat, XElement Element)> BeatsOfBar(
        Bar bar, XElement element, Dictionary<string, XElement> voices, Dictionary<string, XElement> beats)
    {
        // A voice that is not used keeps its place in the list.
        foreach (var (voice, voiceId) in bar.Voices.Zip(IdsOf(element, "Voices")))
        {
            if (!voices.TryGetValue(voiceId, out var voiceElement))
            {
                continue;
            }

            var beatIds = IdsOf(voiceElement, "Beats").Where(id => id != NoneId);
            foreach (var (beat, beatId) in voice.Beats.Zip(beatIds))
            {
                if (beats.TryGetValue(beatId, out var beatElement))
                {
                    yield return (beat, beatElement);
                }
            }
        }
    }

    private static void ReadTrills(Beat beat, XElement element, Dictionary<string, XElement> notes)
    {
        var noteIds = IdsOf(element, "Notes").Where(id => id != NoneId);
        foreach (var (note, noteId) in beat.Notes.Zip(noteIds))
        {
            if (note.IsTrill && notes.TryGetValue(noteId, out var noteElement)
                && PropertyOf(noteElement, GpifPlayingTimes.TrillSpeedId) is { } ticks && ticks > 0)
            {
                note.TrillSpeed = GpifPlayingTimes.NearestSpeed(ticks);
            }
        }
    }

    private static Dictionary<string, XElement> ById(XElement root, string listName, string elementName)
    {
        var elements = new Dictionary<string, XElement>();
        foreach (var element in root.Element(listName)?.Elements(elementName) ?? [])
        {
            elements[element.Attribute("id")?.Value ?? ""] = element;
        }

        return elements;
    }

    private static string[] IdsOf(XElement element, string name) =>
        (element.Element(name)?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static double? PropertyOf(XElement element, string id)
    {
        var property = element.Element("XProperties")?.Elements("XProperty").FirstOrDefault(found => found.Attribute("id")?.Value == id);
        string? written = property?.Elements().FirstOrDefault()?.Value;
        return double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
    }
}
