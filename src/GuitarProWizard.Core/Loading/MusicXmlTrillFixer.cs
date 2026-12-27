using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab's MusicXML reader counts the second note of a trill on a string from the open string, reads "half" as no trill, and carries a wavy line on into other
/// parts. Here each trill is set anew from the file, counted from the pitch of its note; a wavy line without a trill is a vibrato.
/// </summary>
internal static class MusicXmlTrillFixer
{
    private const int NoTrill = -1;

    /// <summary>A trill as its mark says it: the semitones it names (null: the next note name) and the sign at the mark.</summary>
    private sealed record Trill(int? Semitones, string AccidentalMark);

    private sealed record VoiceKey(string Part, string Staff, string Name);

    private sealed record Line(VoiceKey Voice, string Number);

    private static readonly ConditionalWeakTable<Score, List<string>> LeftOff = new();

    public static IReadOnlyList<string> WarningsFor(Score score) => LeftOff.TryGetValue(score, out var warnings) ? warnings : [];

    /// <param name="notes">The note of the song for each note element of the file that made one.</param>
    public static void Fix(Score score, XDocument document, Dictionary<XElement, Note> notes)
    {
        // The written key by part and staff number; "" is every staff of the part.
        var keys = new Dictionary<(string Part, string Staff), int>();
        var open = new Dictionary<Line, Trill?>();
        var lastCovering = new Dictionary<VoiceKey, List<Trill?>>();
        int tooHigh = 0;
        foreach (var element in document.Descendants().Where(element => element.Name.LocalName is "note" or "key"))
        {
            string part = element.Ancestors().FirstOrDefault(ancestor => ancestor.Name.LocalName == "part")?.Attribute("id")?.Value ?? "";
            if (element.Name.LocalName == "key")
            {
                ReadKey(element, part, keys);
                continue;
            }

            var voice = new VoiceKey(part, Child(element, "staff")?.Value.Trim() ?? "1", Child(element, "voice")?.Value.Trim() ?? "1");
            var ornaments = Named(element.Elements(), "notations").SelectMany(notations => Named(notations.Elements(), "ornaments")).ToList();
            var own = OwnTrill(ornaments);
            // A further note of a chord lies under the lines of its first note.
            var covering = Child(element, "chord") is not null && lastCovering.TryGetValue(voice, out var last) ? last : FollowLines(ornaments, voice, own, open);
            lastCovering[voice] = covering;
            if (notes.TryGetValue(element, out var note) && !note.IsPercussion)
            {
                var trill = own ?? covering.FirstOrDefault(line => line is not null);
                int fifths = keys.TryGetValue((part, voice.Staff), out int staffKey) ? staffKey : keys.GetValueOrDefault((part, ""));
                tooHigh += Apply(note, element, trill, fifths);
                MarkVibrato(note, own, covering);
            }
        }

        Warn(score, tooHigh);
    }

    private static void ReadKey(XElement key, string part, Dictionary<(string Part, string Staff), int> keys)
    {
        string staff = key.Attribute("number")?.Value ?? "";
        if (staff.Length == 0)
        {
            foreach (var own in keys.Keys.Where(found => found.Part == part).ToList())
            {
                keys.Remove(own);
            }
        }

        keys[(part, staff)] = (int)Value(key, "fifths");
    }

    private static Trill? OwnTrill(List<XElement> ornaments)
    {
        var mark = ornaments.SelectMany(ornament => Named(ornament.Elements(), "trill-mark")).FirstOrDefault();
        if (mark is null)
        {
            return null;
        }

        int? semitones = mark.Attribute("trill-step")?.Value.Trim() switch
        {
            "half" => 1,
            "whole" => 2,
            "unison" => 0,
            _ => null,
        };
        string accidental = ornaments.SelectMany(ornament => Named(ornament.Elements(), "accidental-mark")).FirstOrDefault()?.Value ?? "";
        return new Trill(semitones, accidental);
    }

    /// <summary>Opens and closes the wavy lines of a note; returns the lines it lies under (a trill, or null for a vibrato line).</summary>
    private static List<Trill?> FollowLines(List<XElement> ornaments, VoiceKey voice, Trill? own, Dictionary<Line, Trill?> open)
    {
        var covering = open.Where(found => found.Key.Voice == voice).Select(found => found.Value).ToList();
        foreach (var wavy in ornaments.SelectMany(ornament => Named(ornament.Elements(), "wavy-line")))
        {
            var line = new Line(voice, wavy.Attribute("number")?.Value ?? "1");
            string type = wavy.Attribute("type")?.Value ?? "";
            if (type == "start")
            {
                open[line] = own;
                covering.Add(own);
            }
            else if (type == "stop")
            {
                open.Remove(line);
            }
        }

        return covering;
    }

    /// <summary>Sets or takes off the trill of the note; returns 1 when the string has no fret high enough for it.</summary>
    private static int Apply(Note note, XElement element, Trill? trill, int fifths)
    {
        var pitch = Child(element, "pitch");
        int semitones = 0;
        if (trill is not null && pitch is not null)
        {
            semitones = trill.Semitones ?? MusicXmlKeyNeighbour.SemitonesTo(pitch, fifths, isAbove: true, trill.AccidentalMark);
        }

        // Set also where IsTrill says no: a step in words ("unison") leaves alphaTab's value as no number at all.
        if (semitones == 0)
        {
            note.TrillValue = NoTrill;
            return 0;
        }

        // As alphaTab stores it: the sounding pitch plus what the staff is written higher or lower.
        double second = note.RealValueWithoutHarmonic + note.Beat.Voice.Bar.Staff.TranspositionPitch + semitones;
        bool isTooHigh = note.IsStringed && second - note.StringTuning > BarRules.HighestFret(note.Beat.Voice.Bar.Staff);
        note.TrillValue = isTooHigh ? NoTrill : second;
        return isTooHigh ? 1 : 0;
    }

    private static void MarkVibrato(Note note, Trill? own, List<Trill?> covering)
    {
        // A note without a line or a trill keeps what it has.
        if (own is null && covering.Count == 0)
        {
            return;
        }

        note.Vibrato = covering.Exists(line => line is null) ? VibratoType.Slight : VibratoType.None;
    }

    private static void Warn(Score score, int tooHigh)
    {
        if (tooHigh == 0)
        {
            return;
        }

        string count = tooHigh.ToString("N0", CultureInfo.InvariantCulture);
        string sentence = tooHigh == 1
            ? "1 trill is left off: its second note would be above the highest fret."
            : $"{count} trills are left off: their second notes would be above the highest fret.";
        LeftOff.AddOrUpdate(score, [sentence]);
    }
}
