using System.Globalization;
using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// What a MusicXML file holds and the song does not take over, in one sentence with a count for each kind. The falls, scoops and very short notes are not named:
/// <see cref="MusicXmlNoteFixer"/> takes them over.
/// </summary>
public static class MusicXmlLostMarks
{
    private const int MostKindsNamed = 5;
    private const string QuarterTone = "quarter-tone";
    private const string CueNote = "cue";
    private const string SostenutoPedal = "sostenuto";
    private const string BarOnBentString = "bar-on-bent-string";

    // The element of a mark and its words for one and for several; the sentence names the kinds in this order. The last two entries of the first line are no
    // element names: they are read from a note.
    private static readonly (string Element, string One, string Several)[] Kinds =
    [
        ("breath-mark", "breath mark", "breath marks"), ("snap-pizzicato", "snap pizzicato", "snap pizzicatos"), (QuarterTone, "quarter tone", "quarter tones"), (CueNote, "cue note", "cue notes"),
        ("caesura", "caesura", "caesuras"),
        ("stopped", "stopped note", "stopped notes"),
        ("open", "open note", "open notes"),
        ("open-string", "open string mark", "open string marks"),
        ("thumb-position", "thumb position mark", "thumb position marks"),
        ("double-tongue", "double tongue mark", "double tongue marks"),
        ("triple-tongue", "triple tongue mark", "triple tongue marks"),
        ("delayed-turn", "delayed turn", "delayed turns"),
        ("delayed-inverted-turn", "delayed inverted turn", "delayed inverted turns"),
        ("shake", "shake", "shakes"),
        ("schleifer", "schleifer", "schleifers"),
        ("stress", "stress mark", "stress marks"),
        ("unstress", "unstress mark", "unstress marks"),
        (SostenutoPedal, "sostenuto pedal mark", "sostenuto pedal marks"),
        (BarOnBentString, "whammy bar move of a bent note", "whammy bar moves of bent notes"),
    ];

    // What is said behind the count of a kind.
    private static readonly Dictionary<string, string> Remarks = new()
    {
        [QuarterTone] = " (played as the nearest plain note)",
        [CueNote] = " (not played)",
    };

    /// <summary>The one sentence about the file, or nothing: also for a file that is no MusicXML and one that ScoreShaper wrote itself.</summary>
    public static List<string> WarningsFor(byte[] fileBytes)
    {
        var document = TryRead(fileBytes);
        if (document is null || IsWrittenByApp(document))
        {
            return [];
        }

        var warnings = LostMarkWarnings(document);
        warnings.AddRange(MusicXmlNoteFixer.InstrumentChanges(document).Select(change =>
            $"Part {change.PartName} changes its instrument at bar {change.Bar}; the page shows the whole part in the written pitch of most of its notes."));
        // Last: writing the tremolos out changes the document.
        int tremolos = MusicXmlTremoloFixer.WriteOut(document);
        if (tremolos > 0)
        {
            string what = tremolos == 1 ? "tremolo between two notes was" : "tremolos between two notes were";
            warnings.Add($"{tremolos} {what} written out as short notes.");
        }

        return warnings;
    }

    private static List<string> LostMarkWarnings(XDocument document)
    {
        var counts = CountsOf(document);
        var found = Kinds.Where(kind => counts.ContainsKey(kind.Element)).ToList();
        if (found.Count == 0)
        {
            return [];
        }

        var named = found.Take(MostKindsNamed).Select(kind =>
        {
            int count = counts[kind.Element];
            return $"{count} {(count == 1 ? kind.One : kind.Several)}{Remarks.GetValueOrDefault(kind.Element, "")}";
        });
        int others = found.Skip(MostKindsNamed).Sum(kind => counts[kind.Element]);
        string rest = others switch { 0 => "", 1 => " and 1 other mark", _ => $" and {others} other marks" };
        return [$"Not taken over from this MusicXML file: {string.Join(", ", named)}{rest}."];
    }

    private static Dictionary<string, int> CountsOf(XDocument document)
    {
        var counts = new Dictionary<string, int>();
        foreach (var element in document.Descendants())
        {
            if (KindOf(element) is { } kind)
            {
                counts[kind] = counts.GetValueOrDefault(kind) + 1;
            }
        }

        return counts;
    }

    /// <summary>The kind an element counts as, or null. The marks of a cue note are not counted: the note itself is.</summary>
    private static string? KindOf(XElement element)
    {
        if (element.Name.LocalName == "note")
        {
            return KindOfNote(element);
        }

        if (element.Name.LocalName == "pedal")
        {
            return element.Attribute("type")?.Value == SostenutoPedal ? SostenutoPedal : null;
        }

        bool isMark = element.Parent?.Name.LocalName is "articulations" or "technical" or "ornaments";
        bool isOfACueNote = element.Ancestors().Any(ancestor => ancestor.Name.LocalName == "note" && Child(ancestor, "cue") is not null);
        return isMark && !isOfACueNote ? element.Name.LocalName : null;
    }

    private static string? KindOfNote(XElement note)
    {
        if (Child(note, "cue") is not null)
        {
            return Child(note, "rest") is null ? CueNote : null;
        }

        var pitch = Child(note, "pitch");
        var alter = pitch is null ? null : Child(pitch, "alter");
        bool isBetweenTwoNotes = alter is not null
            && double.TryParse(alter.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double halfTones) && halfTones != Math.Floor(halfTones);
        if (isBetweenTwoNotes)
        {
            return QuarterTone;
        }

        return MusicXmlWhammyFixer.HasBothKinds(note) ? BarOnBentString : null;
    }
}
