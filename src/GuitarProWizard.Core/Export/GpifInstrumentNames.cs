using System.Text.RegularExpressions;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab's writer names some things otherwise than Guitar Pro does: a six-string guitar "Bass", flats on every tuning, the fret count as a fret,
/// a brush and a second voice that are not there, and a new sound for each sound change. score.gpif is corrected; the song is only read.
/// </summary>
internal static partial class GpifInstrumentNames
{
    private const int LowestGuitarProgram = 24;
    private const int HighestGuitarProgram = 31;
    private const string DrumSoundName = "Drumkit";

    public static string Write(string xml, Score score)
    {
        int index = 0;

        // The file has one Track element for each track of the song, in the same order.
        string tracksDone = TrackElement().Replace(xml, element => CorrectTrack(element.Value, score.Tracks[index++]));
        string withoutBrush = AutoBrush().Replace(tracksDone, "");
        return MultiVoice().Replace(withoutBrush, "<MultiVoice>0$1</MultiVoice>");
    }

    private static string CorrectTrack(string xml, Track track)
    {
        string corrected = FretCount().Replace(xml, "$1Number>$2</Number>");
        corrected = TuningProperty().Replace(corrected, property => Tuning(property.Value, track));
        if (!HasFlatKey(track))
        {
            corrected = TuningFlatProperty().Replace(corrected, "");
        }

        return OneEntryPerSound(corrected, track);
    }

    private static bool HasFlatKey(Track track) => track.Staves.Count > 0 && track.Staves[0].Bars.Count > 0 && (int)track.Staves[0].Bars[0].KeySignature < 0;

    private static string Tuning(string property, Track track)
    {
        int program = (int)track.PlaybackInfo.Program;
        if (program is >= LowestGuitarProgram and <= HighestGuitarProgram)
        {
            property = InstrumentName().Replace(property, "<Instrument>Guitar</Instrument>");
        }

        return HasFlatKey(track) ? property : FlatMark().Replace(property, "");
    }

    /// <summary>One entry for each sound of the track, under its General MIDI name; the sound changes point to it.</summary>
    private static string OneEntryPerSound(string xml, Track track)
    {
        var soundsElement = SoundsElement().Match(xml);
        if (!soundsElement.Success)
        {
            return xml;
        }

        var sounds = XElement.Parse(soundsElement.Value, LoadOptions.PreserveWhitespace);
        var kept = new Dictionary<string, XElement>();
        var newValues = new Dictionary<string, string>();
        var names = new HashSet<string>();
        foreach (var sound in sounds.Elements("Sound").ToList())
        {
            string midi = string.Join(' ', sound.Element("MIDI")!.Elements().Select(part => part.Value));
            string oldValue = ValueOf(sound);
            if (kept.TryGetValue(midi, out var first))
            {
                sound.Remove();
            }
            else
            {
                Rename(sound, UnusedName(sound, track, names));
                kept[midi] = first = sound;
            }

            newValues[oldValue] = ValueOf(first);
        }

        string result = xml.Replace(soundsElement.Value, sounds.ToString(SaveOptions.DisableFormatting), StringComparison.Ordinal);
        return SoundChangeValue().Replace(result, value =>
            newValues.TryGetValue(value.Groups["value"].Value, out string? renamed) ? $"<![CDATA[{renamed}]]>" : value.Value);
    }

    /// <summary>How a sound change names its sound.</summary>
    private static string ValueOf(XElement sound) => $"{sound.Element("Path")!.Value};{sound.Element("Name")!.Value};{sound.Element("Role")!.Value}";

    private static void Rename(XElement sound, string name)
    {
        sound.Element("Name")!.ReplaceNodes(new XCData(name));
        sound.Element("Label")!.ReplaceNodes(new XCData(name));
    }

    // Two banks of one program have the same General MIDI name, so the later one gets a number.
    private static string UnusedName(XElement sound, Track track, HashSet<string> names)
    {
        int program = int.Parse(sound.Element("MIDI")!.Element("Program")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        string plain = track.IsPercussion ? DrumSoundName : InstrumentFamilies.SoundName(program);
        string name = plain;
        for (int number = 2; !names.Add(name); number++)
        {
            name = $"{plain} {number}";
        }

        return name;
    }

    [GeneratedRegex("<Track id=.*?</Track>", RegexOptions.Singleline)]
    private static partial Regex TrackElement();

    [GeneratedRegex("(<Property name=\"FretCount\">\\s*<)Fret>([0-9]+)</Fret>")]
    private static partial Regex FretCount();

    [GeneratedRegex("<Property name=\"Tuning\">.*?</Property>", RegexOptions.Singleline)]
    private static partial Regex TuningProperty();

    [GeneratedRegex("<Property name=\"TuningFlat\">\\s*<Enable\\s*/>\\s*</Property>")]
    private static partial Regex TuningFlatProperty();

    [GeneratedRegex("<Instrument>[^<]*</Instrument>")]
    private static partial Regex InstrumentName();

    [GeneratedRegex("<Flat\\s*/>")]
    private static partial Regex FlatMark();

    [GeneratedRegex("<Sounds>.*?</Sounds>", RegexOptions.Singleline)]
    private static partial Regex SoundsElement();

    [GeneratedRegex("<!\\[CDATA\\[(?<value>[^\\]]*)\\]\\]>")]
    private static partial Regex SoundChangeValue();

    [GeneratedRegex("<AutoBrush\\s*/>")]
    private static partial Regex AutoBrush();

    [GeneratedRegex("<MultiVoice>1(>|&gt;)</MultiVoice>")]
    private static partial Regex MultiVoice();
}
