using System.Globalization;
using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A tremolo between two notes means: play them quickly in turn. alphaTab's reader and Guitar Pro have no such sign (each note would repeat itself), so before
/// the file is read each pair is written out as short notes. A pair whose time cannot be cut into such notes stays as it is.
/// </summary>
public static class MusicXmlTremoloFixer
{
    // Strokes per quarter note for one, two and three or more strokes: eighths, sixteenths, thirty-seconds.
    private static readonly (int PerQuarter, string Type)[] Strokes = [(2, "eighth"), (4, "16th"), (8, "32nd")];

    // What a further note of the two keeps: its pitch and place, none of the marks.
    private static readonly HashSet<string> KeptByAFurtherNote =
        ["chord", "pitch", "unpitched", "duration", "instrument", "voice", "type", "stem", "notehead", "staff"];

    private static readonly HashSet<string> CountedInDivisions = ["divisions", "duration", "offset"];

    /// <summary>One side of a pair: a note with the further notes of its chord.</summary>
    private sealed record Side(List<XElement> Notes, int Divisions);

    /// <summary>
    /// The two sides and how the short notes look: <c>Actual</c> in the time of <c>Normal</c> (1 and 1 outside a tuplet), and how many of them fit into the
    /// time of the pair.
    /// </summary>
    private sealed record Pair(Side First, Side Second, int PerQuarter, string Type, int Actual, int Normal, int Count);

    /// <summary>The same bytes for a file without such a pair.</summary>
    public static byte[] Fix(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        return document is null || WriteOut(document) == 0 ? fileBytes : ToBytes(document);
    }

    /// <summary>Writes out every pair of the document that can be cut evenly; returns how many.</summary>
    public static int WriteOut(XDocument document) => Parts(document).Sum(WriteOutPart);

    private static int WriteOutPart(List<XElement> measures)
    {
        var pairs = PairsOf(measures);
        if (pairs.Count == 0)
        {
            return 0;
        }

        // Where a short note is no whole number of divisions, the whole part gets finer divisions.
        int scale = pairs.Select(ScaleNeeded).Aggregate(1, LeastCommonMultiple);
        if (scale > 1)
        {
            Multiply(measures, scale);
        }

        pairs.ForEach(pair => Replace(pair, scale));
        return pairs.Count;
    }

    private static List<Pair> PairsOf(List<XElement> measures)
    {
        var pairs = new List<Pair>();
        int divisions = 1;
        foreach (var measure in measures)
        {
            var sides = new List<Side>();
            foreach (var element in measure.Elements())
            {
                if (element.Name.LocalName == "attributes" && Number(element, "divisions") is > 0 and var changed)
                {
                    divisions = changed;
                }
                else if (element.Name.LocalName == "note" && Child(element, "grace") is null && Child(element, "cue") is null)
                {
                    AddToSides(sides, element, divisions);
                }
            }

            for (int index = 0; index < sides.Count; index++)
            {
                if (PairAt(sides, index) is { } pair)
                {
                    pairs.Add(pair);
                }
            }
        }

        return pairs;
    }

    private static void AddToSides(List<Side> sides, XElement note, int divisions)
    {
        if (Child(note, "chord") is not null && sides.Count > 0)
        {
            sides[^1].Notes.Add(note);
            return;
        }

        sides.Add(new Side([note], divisions));
    }

    private static Pair? PairAt(List<Side> sides, int index)
    {
        var first = sides[index];
        if (TremoloOf(first, "start") is not { } tremolo)
        {
            return null;
        }

        var second = sides.Skip(index + 1).FirstOrDefault(side => LineOf(side) == LineOf(first));
        if (second is null || TremoloOf(second, "stop") is null)
        {
            return null;
        }

        int strokes = int.TryParse(tremolo.Value.Trim(), CultureInfo.InvariantCulture, out int number) ? Math.Clamp(number, 1, Strokes.Length) : Strokes.Length;
        var (perQuarter, type) = Strokes[strokes - 1];
        // MusicXML writes the pair as a tuplet of 2 to 1, which may stand on top of a real tuplet (6 to 2 in a triplet).
        var tuplet = Child(first.Notes[0], "time-modification");
        int actual = tuplet is null ? 1 : Math.Max(1, Number(tuplet, "actual-notes"));
        int normal = tuplet is null ? 1 : Math.Max(1, Number(tuplet, "normal-notes")) * 2;
        int common = GreatestCommonDivisor(actual, normal);
        (actual, normal) = (actual / common, normal / common);
        int total = Number(first.Notes[0], "duration") + Number(second.Notes[0], "duration");
        int shortNotes = total * perQuarter * actual;
        int size = first.Divisions * normal;
        bool isEven = shortNotes % size == 0 && shortNotes / size >= 2;
        return isEven ? new Pair(first, second, perQuarter, type, actual, normal, shortNotes / size) : null;
    }

    private static XElement? TremoloOf(Side side, string type) => side.Notes
        .SelectMany(note => Named(note.Elements(), "notations"))
        .SelectMany(notations => Named(notations.Elements(), "ornaments"))
        .SelectMany(ornaments => Named(ornaments.Elements(), "tremolo"))
        .FirstOrDefault(tremolo => tremolo.Attribute("type")?.Value == type);

    private static (string? Voice, string Staff) LineOf(Side side) =>
        (Child(side.Notes[0], "voice")?.Value, Child(side.Notes[0], "staff")?.Value ?? "1");

    private static int Number(XElement element, string name) => (int)Value(element, name);

    private static int ScaleNeeded(Pair pair)
    {
        int size = pair.PerQuarter * pair.Actual;
        return size / GreatestCommonDivisor(pair.First.Divisions * pair.Normal, size);
    }

    private static int GreatestCommonDivisor(int first, int second) => second == 0 ? first : GreatestCommonDivisor(second, first % second);

    private static int LeastCommonMultiple(int first, int second) => first / GreatestCommonDivisor(first, second) * second;

    private static void Multiply(List<XElement> measures, int scale)
    {
        var counted = measures.SelectMany(measure => measure.Descendants()).Where(element => CountedInDivisions.Contains(element.Name.LocalName)).ToList();
        foreach (var element in counted)
        {
            if (double.TryParse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                element.Value = (value * scale).ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private static void Replace(Pair pair, int scale)
    {
        int duration = pair.First.Divisions * scale * pair.Normal / (pair.PerQuarter * pair.Actual);
        // The notes that start in the time of the first note stand where it stood, so a mark between the two keeps its place.
        int beforeTheSecond = Math.Min(pair.Count - 1, Number(pair.First.Notes[0], "duration") / duration);
        var turns = Enumerable.Range(0, pair.Count).Select(turn => TurnOf(pair, turn, duration)).ToList();
        CarryOnward(pair, turns);
        pair.First.Notes[0].AddBeforeSelf(turns.Take(beforeTheSecond).SelectMany(notes => notes));
        pair.Second.Notes[0].AddBeforeSelf(turns.Skip(beforeTheSecond).SelectMany(notes => notes));
        pair.First.Notes.Concat(pair.Second.Notes).ToList().ForEach(note => note.Remove());
    }

    /// <summary>The notes of one turn. The first turn of each side keeps that side's marks and words, but not what leads on from it.</summary>
    private static List<XElement> TurnOf(Pair pair, int turn, int duration)
    {
        bool isFirstSide = turn % 2 == 0;
        var side = isFirstSide ? pair.First : pair.Second;
        return side.Notes.Select(note =>
        {
            var copy = new XElement(note);
            if (turn >= 2)
            {
                copy.Elements().Where(element => !KeptByAFurtherNote.Contains(element.Name.LocalName)).ToList().ForEach(element => element.Remove());
            }

            Shorten(copy, pair, duration);
            OnwardMarks(copy, takesSlurs: !isFirstSide).ToList().ForEach(mark => mark.Remove());
            return copy;
        }).ToList();
    }

    private static void Shorten(XElement note, Pair pair, int duration)
    {
        var space = note.Name.Namespace;
        note.Elements().Where(element => element.Name.LocalName is "dot" or "beam" or "type" or "time-modification").ToList()
            .ForEach(element => element.Remove());
        Named(note.Elements(), "notations").Elements().Where(element => element.Name.LocalName == "ornaments")
            .Elements().Where(element => element.Name.LocalName == "tremolo").ToList().ForEach(element => element.Remove());
        var length = Child(note, "duration")!;
        length.Value = duration.ToString(CultureInfo.InvariantCulture);
        var type = new XElement(space + "type", pair.Type);
        length.AddAfterSelf(type);
        if (pair.Actual != pair.Normal)
        {
            type.AddAfterSelf(new XElement(space + "time-modification",
                new XElement(space + "actual-notes", pair.Actual), new XElement(space + "normal-notes", pair.Normal)));
        }
    }

    // A tie that starts goes on from the last note of its pitch; the slurs of the second side belong to the end of the pair.
    private static IEnumerable<XElement> OnwardMarks(XElement note, bool takesSlurs)
    {
        var ties = Named(note.Elements(), "tie").Where(element => element.Attribute("type")?.Value == "start");
        var notations = Named(note.Elements(), "notations").Elements()
            .Where(element => (element.Name.LocalName == "tied" && element.Attribute("type")?.Value == "start") || (takesSlurs && element.Name.LocalName == "slur"));
        return ties.Concat(notations);
    }

    private static void CarryOnward(Pair pair, List<List<XElement>> turns)
    {
        for (int side = 0; side < 2; side++)
        {
            var sources = (side == 0 ? pair.First : pair.Second).Notes;
            int lastTurnOfSide = (pair.Count - 1) % 2 == side ? pair.Count - 1 : pair.Count - 2;
            for (int index = 0; index < sources.Count; index++)
            {
                foreach (var mark in OnwardMarks(sources[index], takesSlurs: side == 1))
                {
                    // A slur ends the phrase on the very last note, a tie holds the last note of its own pitch.
                    var target = turns[mark.Name.LocalName == "slur" ? pair.Count - 1 : lastTurnOfSide];
                    Append(target[Math.Min(index, target.Count - 1)], mark);
                }
            }
        }
    }

    private static void Append(XElement note, XElement mark) =>
        note.Add(mark.Name.LocalName == "tie" ? new XElement(mark) : new XElement(note.Name.Namespace + "notations", new XElement(mark)));
}
