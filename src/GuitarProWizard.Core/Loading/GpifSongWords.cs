using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A Guitar Pro 6 to 8 file says for the words of each track whether they belong under its notes (the mark "dispatched"), which alphaTab does not read: it laid
/// them one by one under the notes, also under drum hits. Words that do not belong there are taken off and kept in the song's Notice, as for old songs.
/// </summary>
internal static class GpifSongWords
{
    private sealed record TrackWords(int TrackIndex, string Text);

    // The songs whose words were moved to the Notice, so the run can say so without reading the file a second time.
    private static readonly ConditionalWeakTable<Score, string> Moved = new();

    public static bool HasMovedWords(Score score) => Moved.TryGetValue(score, out _);

    public static void Fix(Score score, string? scoreText)
    {
        var tracks = ReadTracks(scoreText);
        if (tracks.Count == 0)
        {
            return;
        }

        foreach (var words in tracks.Where(words => words.TrackIndex < score.Tracks.Count))
        {
            foreach (var beat in ScoreFacts.AllBeats(score.Tracks[words.TrackIndex]))
            {
                beat.Lyrics = null;
            }
        }

        // The same text of several tracks once.
        string joined = string.Join("\n", tracks.Select(words => words.Text).Distinct());
        OldSongWords.AddToNotices(score, joined);
        Moved.AddOrUpdate(score, joined);
    }

    /// <summary>The tracks whose words are marked as not under the notes, in the order alphaTab gives the tracks.</summary>
    private static List<TrackWords> ReadTracks(string? scoreText)
    {
        var found = new List<TrackWords>();
        var root = RootOf(scoreText);
        if (root is null)
        {
            return found;
        }

        string[] order = (root.Element("MasterTrack")?.Element("Tracks")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var tracks = root.Element("Tracks")?.Elements("Track").ToList() ?? [];
        for (int index = 0; index < order.Length; index++)
        {
            var lyrics = tracks.Find(track => track.Attribute("id")?.Value == order[index])?.Element("Lyrics");
            if (!string.Equals(lyrics?.Attribute("dispatched")?.Value, "false", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parts = lyrics!.Elements("Line").Select(PartOf).Where(part => part.Length > 0).ToList();
            if (parts.Count > 0)
            {
                found.Add(new TrackWords(index, string.Join("\n", parts)));
            }
        }

        return found;
    }

    private static string PartOf(XElement line)
    {
        // The file counts the bar a text starts in from 0.
        int offset = int.TryParse(line.Element("Offset")?.Value, CultureInfo.InvariantCulture, out int bar) ? bar : 0;
        return OldSongWords.PartOf(offset + 1, line.Element("Text")?.Value ?? "");
    }

    private static XElement? RootOf(string? scoreText)
    {
        // Most songs have no such mark: their text, which can be large, is not parsed.
        bool hasTheMark = scoreText is not null && (scoreText.Contains("dispatched=\"false\"", StringComparison.OrdinalIgnoreCase)
            || scoreText.Contains("dispatched='false'", StringComparison.OrdinalIgnoreCase));
        if (!hasTheMark)
        {
            return null;
        }

        try
        {
            return XDocument.Parse(scoreText!).Root;
        }
        catch (XmlException)
        {
            // alphaTab read the file, so it is a song; only its words stay where alphaTab laid them.
            return null;
        }
    }
}
