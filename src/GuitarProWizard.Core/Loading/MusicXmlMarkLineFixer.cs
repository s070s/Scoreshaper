using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Palm mute and let ring of a MusicXML song are a text with a dashed line. alphaTab's reader knows two spellings only, marks the beat and not its
/// notes, and ends a line only when its stop has the text too, so every later note had the mark. The lines are read from the file again, by part,
/// staff and number, from their start to their stop, and the notes in between get the mark.
/// </summary>
internal static class MusicXmlMarkLineFixer
{
    private const double TickTolerance = 2;

    private enum Mark
    {
        PalmMute,
        LetRing,
    }

    private static readonly Dictionary<string, Mark> MarkOfWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["P.M."] = Mark.PalmMute,
        ["PM"] = Mark.PalmMute,
        ["let ring"] = Mark.LetRing,
        ["LetRing"] = Mark.LetRing,
    };

    private readonly record struct Place(int Bar, double Ticks);

    private sealed record Line(Mark Mark, int Staff, Place Start, Place End);

    public static void Fix(Score score, MusicXmlContent content)
    {
        // alphaTab's own marks of the beats go first: they run on past the end of the line.
        foreach (var beat in ScoreFacts.AllBeats(score))
        {
            beat.IsPalmMute = beat.Notes.Any(note => note.IsPalmMute);
            beat.IsLetRing = beat.Notes.Any(note => note.IsLetRing);
        }

        foreach (var (track, part) in score.Tracks.Zip(content.Parts))
        {
            foreach (var line in LinesOf(part))
            {
                // A notes staff that was linked to a tab staff is gone, and its lines belong to the staff that stayed.
                var staff = track.Staves[Math.Min(line.Staff, track.Staves.Count) - 1];
                Give(staff, line);
            }
        }
    }

    private static List<Line> LinesOf(MusicXmlSourcePart part)
    {
        var lines = new List<Line>();
        var open = new Dictionary<(int Staff, string Number), Line>();
        var inMusicOrder = part.Directions
            .Where(direction => direction.Element.Name.LocalName == "direction")
            .OrderBy(direction => direction.Bar)
            .ThenBy(TicksOf);
        foreach (var direction in inMusicOrder)
        {
            var types = MusicXmlFile.Named(direction.Element.Elements(), "direction-type").Elements().ToList();
            var dashes = types.FirstOrDefault(element => element.Name.LocalName == "dashes");
            if (dashes is null)
            {
                continue;
            }

            int staff = MusicXmlFile.Child(direction.Element, "staff") is null ? direction.LastStaff : (int)MusicXmlFile.Value(direction.Element, "staff");
            var key = (Math.Max(1, staff), dashes.Attribute("number")?.Value ?? "1");
            var place = new Place(direction.Bar, TicksOf(direction));
            string type = dashes.Attribute("type")?.Value ?? "";
            if (type is "start" or "stop" && open.Remove(key, out var line))
            {
                lines.Add(line with { End = place });
            }

            if (type == "start" && MarkOf(types) is { } mark)
            {
                // A line without a stop goes on to the end of the part.
                open[key] = new Line(mark, key.Item1, place, new Place(int.MaxValue, 0));
            }
        }

        lines.AddRange(open.Values);
        return lines;
    }

    private static double TicksOf(MusicXmlDirection direction) =>
        direction.Ticks + (MusicXmlFile.Value(direction.Element, "offset") * direction.TicksPerDivision);

    private static Mark? MarkOf(List<XElement> types)
    {
        foreach (var words in types.Where(element => element.Name.LocalName == "words"))
        {
            if (MarkOfWords.TryGetValue(words.Value.Trim(), out var mark))
            {
                return mark;
            }
        }

        return null;
    }

    private static void Give(Staff staff, Line line)
    {
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);
        foreach (var beat in beats.Where(beat => IsUnder(beat, line)))
        {
            Give(beat, line.Mark);
        }
    }

    // From the start of the line up to, but not with, the place of its stop.
    private static bool IsUnder(Beat beat, Line line)
    {
        var place = new Place((int)beat.Voice.Bar.Index, beat.DisplayStart);
        return !IsBefore(place, line.Start) && IsBefore(place, line.End);
    }

    private static bool IsBefore(Place first, Place second) =>
        first.Bar < second.Bar || (first.Bar == second.Bar && first.Ticks < second.Ticks - TickTolerance);

    private static void Give(Beat beat, Mark mark)
    {
        if (mark == Mark.PalmMute)
        {
            beat.IsPalmMute = true;
            foreach (var note in beat.Notes)
            {
                note.IsPalmMute = true;
            }

            return;
        }

        beat.IsLetRing = true;
        foreach (var note in beat.Notes)
        {
            note.IsLetRing = true;
        }
    }
}
