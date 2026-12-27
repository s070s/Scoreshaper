using System.Globalization;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab numbers the verses of a part in the order it meets their lyric numbers, so a song whose verse 2 begins first had its verses the wrong way round.
/// The lines are put in the order of the numbers; lines named by no number keep their order behind them.
/// </summary>
internal static class MusicXmlVerseOrderFixer
{
    public static void Fix(Score score, MusicXmlContent content)
    {
        foreach (var (track, part) in score.Tracks.Zip(content.Parts))
        {
            var met = LyricNumbers(part.Measures);
            // The places alphaTab gave the lines, in the order the lines are to stand in.
            var order = Enumerable.Range(0, met.Count).OrderBy(place => NumberOf(met[place])).ToList();
            if (!order.SequenceEqual(Enumerable.Range(0, met.Count)))
            {
                PutInOrder(track, order);
            }
        }
    }

    // A cue note is a rest for alphaTab, so its words are not counted.
    private static List<string> LyricNumbers(List<XElement> measures) =>
        measures.SelectMany(measure => Named(measure.Elements(), "note"))
            .Where(note => Child(note, "cue") is null)
            .SelectMany(note => Named(note.Elements(), "lyric"))
            .Select(lyric => lyric.Attribute("number")?.Value ?? "")
            .Distinct()
            .ToList();

    private static int NumberOf(string name) => int.TryParse(name, CultureInfo.InvariantCulture, out int number) ? number : int.MaxValue;

    private static void PutInOrder(Track track, List<int> order)
    {
        foreach (var beat in ScoreFacts.AllBeats(track).Where(beat => beat.Lyrics is not null))
        {
            var lines = beat.Lyrics!.ToList();
            beat.Lyrics = [.. order.Select(place => place < lines.Count ? lines[place] : "")];
        }
    }
}
