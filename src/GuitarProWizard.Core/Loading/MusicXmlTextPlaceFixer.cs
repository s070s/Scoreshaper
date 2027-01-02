using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader hangs a text on the next note it reads, so a text behind the last note of a bar went to the next bar or the
/// next part, and of two texts at one note one was lost. The texts are placed again from the file, by part, staff and place in the measure.
/// </summary>
internal static class MusicXmlTextPlaceFixer
{
    private const double TickTolerance = 2;

    /// <param name="Words">The whole text of one direction.</param>
    /// <param name="Pieces">Its words elements (a change of font starts a new one); alphaTab reads one of them alone.</param>
    private sealed record FileText(int Staff, int Bar, double Ticks, string Words, string[] Pieces);

    /// <summary><paramref name="fileBytes"/> is the file as given: words that became a jump sign are taken out again here.</summary>
    public static void Fix(Score score, byte[] fileBytes)
    {
        var content = MusicXmlContent.TryRead(MusicXmlJumpFixer.RemoveSignWords(fileBytes));
        if (content is null)
        {
            return;
        }

        var textsOfParts = content.Parts.Select(TextsOf).ToList();
        var allWords = textsOfParts.SelectMany(texts => texts).SelectMany(text => text.Pieces).ToHashSet();
        if (allWords.Count == 0)
        {
            return;
        }

        // Only a text of the file is taken off; it gets its right place below. A chord of the song map stays: it was no text of the file.
        foreach (var beat in Building.ScoreFacts.AllBeats(score).Where(beat => !string.IsNullOrEmpty(beat.Text)))
        {
            string[] chords = [.. MapAnchor.PartsOf(beat.Text).Where(MapChordNames.IsChordText)];
            string rest = chords.Aggregate(beat.Text ?? "", (text, chord) => MapAnchor.Without(text, chord) ?? "");
            if (allWords.Contains(MusicXmlSpaceFixer.Plain(rest)))
            {
                beat.Text = chords.Length == 0 ? null : chords.Aggregate("", MapAnchor.Added);
            }
        }

        foreach (var (track, texts) in score.Tracks.Zip(textsOfParts))
        {
            Place(track, texts);
        }
    }

    private static List<FileText> TextsOf(MusicXmlSourcePart part)
    {
        var texts = new List<FileText>();
        foreach (var direction in part.Directions.Where(direction => direction.Element.Name.LocalName == "direction"))
        {
            var element = direction.Element;
            int staff = MusicXmlFile.Child(element, "staff") is null ? direction.LastStaff : (int)MusicXmlFile.Value(element, "staff");
            double ticks = direction.Ticks + (MusicXmlFile.Value(element, "offset") * direction.TicksPerDivision);
            var types = MusicXmlFile.Named(element.Elements(), "direction-type").Elements().ToList();
            // The words of a dashed line ("P.M.", "cresc.") are no text of the song: alphaTab leaves them out too.
            if (types.Any(child => child.Name.LocalName == "dashes"))
            {
                continue;
            }

            string[] pieces = [.. types.Where(child => child.Name.LocalName == "words")
                .Select(child => MusicXmlSpaceFixer.Plain(child.Value))
                .Where(text => text.Length > 0)];
            if (pieces.Length > 0)
            {
                texts.Add(new FileText(Math.Max(1, staff), direction.Bar, ticks, string.Join(" ", pieces), pieces));
            }
        }

        return texts;
    }

    private static void Place(Track track, List<FileText> texts)
    {
        var placed = new Dictionary<Beat, List<string>>();
        foreach (var text in texts.OrderBy(text => text.Bar).ThenBy(text => text.Ticks))
        {
            // A notes staff that was linked to a tab staff is gone, and its texts belong to the staff that stayed.
            var staff = track.Staves[Math.Min(text.Staff, track.Staves.Count) - 1];
            if (text.Bar >= staff.Bars.Count || BeatAt(staff.Bars[text.Bar], text.Ticks) is not { } beat)
            {
                continue;
            }

            if (!placed.TryGetValue(beat, out var words))
            {
                words = [];
                placed[beat] = words;
            }

            words.Add(text.Words);
        }

        foreach (var (beat, words) in placed)
        {
            string chords = MapAnchor.PartsOf(beat.Text).Where(MapChordNames.IsChordText).Aggregate("", MapAnchor.Added);
            beat.Text = chords.Length == 0 ? Joined(words) : MapAnchor.Added(Joined(words), chords);
        }
    }

    /// <summary>The texts of one beat; a scale of the song map stays a text of its own.</summary>
    private static string Joined(List<string> words)
    {
        string own = string.Join(", ", words.Where(text => MapScaleText.Parse(text) is null));
        return words.Where(text => MapScaleText.Parse(text) is not null).Aggregate(own, MapAnchor.Added);
    }

    // The beat that starts at the place, else the last one of the bar that starts before it; the first voice comes first.
    private static Beat? BeatAt(Bar bar, double ticks)
    {
        var beats = bar.Voices.SelectMany(voice => voice.Beats).Where(beat => !beat.IsEmpty && beat.GraceType == GraceType.None).ToList();
        var there = beats.FirstOrDefault(beat => Math.Abs(beat.DisplayStart - ticks) < TickTolerance);
        return there ?? beats.Where(beat => beat.DisplayStart < ticks).MaxBy(beat => beat.DisplayStart) ?? beats.FirstOrDefault();
    }
}
