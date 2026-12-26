using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader keeps one loudness and one octave line for the whole file, in the order of the text. So loudness marks, octave lines, hairpins
/// and slash signs are worked out again from the file, for each part and staff by the place of each beat in the song. Run it after every repair that
/// finishes the song again.
/// </summary>
public static class MusicXmlLoudnessFixer
{
    // A file's divisions and the song's ticks may differ by a little rounding.
    private const double Tolerance = 5;
    private const int EveryStaff = 0;

    private static readonly HashSet<DynamicValue> OneBeatMarks =
    [
        DynamicValue.SF, DynamicValue.SFZ, DynamicValue.SFFZ, DynamicValue.FZ, DynamicValue.RF, DynamicValue.RFZ,
        DynamicValue.FP, DynamicValue.SFP, DynamicValue.SFPP,
    ];

    private static readonly HashSet<DynamicValue> PianoFollows = [DynamicValue.FP, DynamicValue.SFP, DynamicValue.SFPP];

    private readonly record struct Place(int Bar, double Ticks) : IComparable<Place>
    {
        public int CompareTo(Place other) => Bar != other.Bar ? Bar.CompareTo(other.Bar) : Ticks.CompareTo(other.Ticks);

        public bool IsReachedAt(Place beat) => beat.Bar > Bar || (beat.Bar == Bar && beat.Ticks >= Ticks - Tolerance);
    }

    private sealed record Loudness(Place Place, int Staff, DynamicValue Value);

    /// <summary>The start or stop of a line: an octave line, a hairpin or a slash sign. A stop has no start value.</summary>
    private sealed record LineMark(Place Place, int Staff, string Line, bool IsStart, Ottavia Octave = Ottavia.Regular, CrescendoType Hairpin = CrescendoType.None);

    private sealed record Marks(List<Loudness> Loudness, List<LineMark> Lines);

    public static void Fix(Score score, XDocument document)
    {
        foreach (var (track, measures) in score.Tracks.Zip(MusicXmlFile.Parts(document)))
        {
            var marks = Read(measures);
            for (int staff = 0; staff < track.Staves.Count; staff++)
            {
                Apply(track.Staves[staff], staff + 1, marks);
            }
        }
    }

    private static Marks Read(List<XElement> measures)
    {
        var marks = new Marks([], []);
        foreach (var item in MusicXmlFile.Items(measures))
        {
            string name = item.Element.Name.LocalName;
            if (name == "direction")
            {
                ReadDirection(item, marks);
            }
            else if (name == "note")
            {
                ReadNote(item, marks);
            }
            else if (name == "attributes")
            {
                ReadSlash(item, marks);
            }
        }

        return marks;
    }

    private static void ReadDirection(MusicXmlDirection direction, Marks marks)
    {
        int staff = MusicXmlFile.Child(direction.Element, "staff") is null ? EveryStaff : (int)MusicXmlFile.Value(direction.Element, "staff");
        double offset = MusicXmlFile.Value(direction.Element, "offset") * direction.TicksPerDivision;
        var place = new Place(direction.Bar, Math.Max(0, direction.Ticks + offset));
        foreach (var child in MusicXmlFile.Named(direction.Element.Elements(), "direction-type").Elements())
        {
            string type = child.Attribute("type")?.Value ?? "";
            string number = child.Attribute("number")?.Value ?? "1";
            if (child.Name.LocalName == "dynamics")
            {
                marks.Loudness.AddRange(ValuesOf(child).Select(value => new Loudness(place, staff, value)));
            }
            else if (child.Name.LocalName == "wedge" && type != "continue")
            {
                marks.Lines.Add(new LineMark(place, staff, "hairpin " + number, type != "stop", Hairpin: HairpinOf(type)));
            }
            else if (child.Name.LocalName == "octave-shift" && type != "continue")
            {
                marks.Lines.Add(new LineMark(place, staff, "octave", type != "stop", Octave: OctaveOf(type, child.Attribute("size")?.Value)));
            }
        }
    }

    private static void ReadNote(MusicXmlDirection note, Marks marks)
    {
        int staff = MusicXmlFile.Child(note.Element, "staff") is null ? 1 : (int)MusicXmlFile.Value(note.Element, "staff");
        var place = new Place(note.Bar, note.Ticks);
        var written = MusicXmlFile.Named(note.Element.Elements(), "notations").Elements().Where(child => child.Name.LocalName == "dynamics");
        marks.Loudness.AddRange(written.SelectMany(ValuesOf).Select(value => new Loudness(place, staff, value)));
    }

    private static void ReadSlash(MusicXmlDirection attributes, Marks marks)
    {
        foreach (var style in MusicXmlFile.Named(attributes.Element.Elements(), "measure-style"))
        {
            if (MusicXmlFile.Child(style, "slash") is { } slash)
            {
                int staff = int.TryParse(style.Attribute("number")?.Value, out int number) ? number : EveryStaff;
                marks.Lines.Add(new LineMark(new Place(attributes.Bar, attributes.Ticks), staff, "slash", slash.Attribute("type")?.Value != "stop"));
            }
        }
    }

    private static IEnumerable<DynamicValue> ValuesOf(XElement dynamics)
    {
        foreach (var mark in dynamics.Elements())
        {
            if (Enum.TryParse(mark.Name.LocalName, ignoreCase: true, out DynamicValue value))
            {
                yield return value;
            }
        }
    }

    private static CrescendoType HairpinOf(string type) => type switch
    {
        "crescendo" => CrescendoType.Crescendo,
        "diminuendo" => CrescendoType.Decrescendo,
        _ => CrescendoType.None,
    };

    // MusicXML's "down" means the notes are written lower than they sound (8va), as alphaTab reads it.
    private static Ottavia OctaveOf(string type, string? size) => (type, size) switch
    {
        ("down", "15") => Ottavia._15ma,
        ("down", _) => Ottavia._8va,
        ("up", "15") => Ottavia._15mb,
        ("up", _) => Ottavia._8vb,
        _ => Ottavia.Regular,
    };

    /// <summary>Walks the staff's beats in song order and gives each what is in force at its place.</summary>
    private static void Apply(Staff staff, int staffNumber, Marks marks)
    {
        // A part with one staff takes every mark: two linked staves of the file may have become this one.
        bool Counts(int markStaff) => staff.Track.Staves.Count == 1 || markStaff == EveryStaff || markStaff == staffNumber;
        var loudness = new Queue<Loudness>(marks.Loudness.Where(mark => Counts(mark.Staff)).OrderBy(mark => mark.Place));
        var lines = new Queue<LineMark>(marks.Lines.Where(mark => Counts(mark.Staff)).OrderBy(mark => mark.Place));
        var open = new Dictionary<string, LineMark>();
        var current = DynamicValue.F;
        var beats = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).GroupBy(PlaceOf).OrderBy(group => group.Key);
        foreach (var group in beats)
        {
            var sounding = TakeLoudness(loudness, group.Key, ref current);
            while (lines.TryPeek(out var line) && line.Place.IsReachedAt(group.Key))
            {
                TakeLine(lines.Dequeue(), open);
            }

            foreach (var beat in group)
            {
                Give(beat, sounding, open);
            }
        }
    }

    /// <summary>A grace note goes with the beat it leads to.</summary>
    private static Place PlaceOf(Beat beat)
    {
        var main = beat;
        while (main.GraceType != GraceType.None && main.NextBeat is { } next)
        {
            main = next;
        }

        return new Place((int)main.Voice.Bar.Index, main.PlaybackStart);
    }

    private static DynamicValue TakeLoudness(Queue<Loudness> marks, Place beat, ref DynamicValue current)
    {
        DynamicValue? accent = null;
        while (marks.TryPeek(out var mark) && mark.Place.IsReachedAt(beat))
        {
            var value = marks.Dequeue().Value;
            if (!OneBeatMarks.Contains(value))
            {
                current = value;
                continue;
            }

            accent = value;
            current = PianoFollows.Contains(value) ? DynamicValue.P : current;
        }

        return accent ?? current;
    }

    private static void TakeLine(LineMark mark, Dictionary<string, LineMark> open)
    {
        if (mark.IsStart)
        {
            open[mark.Line] = mark;
            return;
        }

        open.Remove(mark.Line);
    }

    private static void Give(Beat beat, DynamicValue loudness, Dictionary<string, LineMark> open)
    {
        beat.Dynamics = loudness;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = loudness;
        }

        beat.Ottava = open.TryGetValue("octave", out var octave) ? octave.Octave : Ottavia.Regular;
        beat.Crescendo = open.FirstOrDefault(line => line.Key.StartsWith("hairpin", StringComparison.Ordinal)).Value?.Hairpin ?? CrescendoType.None;
        beat.Slashed = open.ContainsKey("slash");
    }
}
