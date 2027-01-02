using System.Globalization;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>The words for the properties of a note and for their values, the same on every page, chart and report.</summary>
public static class PropertyText
{
    private const double QuarterTicks = 960;

    private static readonly string[] LoudnessMarks = ["ppp", "pp", "p", "mp", "mf", "f", "ff", "fff"];

    private static readonly string[] NoteValueNames = ["Whole", "1/2", "1/4", "1/8", "1/16", "1/32", "1/64"];

    private static readonly Dictionary<NoteProperty, string> Names = new()
    {
        [NoteProperty.Start] = "Start",
        [NoteProperty.Length] = "Length",
        [NoteProperty.Pitch] = "Note",
        [NoteProperty.NoteName] = "Note without octave",
        [NoteProperty.Octave] = "Octave",
        [NoteProperty.Interval] = "Interval to the note before",
        [NoteProperty.ScaleStep] = "Scale step",
        [NoteProperty.ChordRoot] = "Chord root",
        [NoteProperty.ChordKind] = "Chord kind",
        [NoteProperty.PlaceInBar] = "Place in the bar",
        [NoteProperty.Beat] = "Beat",
        [NoteProperty.IsTriplet] = "Straight or triplet",
        [NoteProperty.Loudness] = "Loudness",
        [NoteProperty.String] = "String",
        [NoteProperty.Fret] = "Fret",
        [NoteProperty.Technique] = "Technique",
        [NoteProperty.Track] = "Track",
        [NoteProperty.Bar] = "Bar",
        [NoteProperty.Section] = "Section",
        [NoteProperty.Tempo] = "Tempo",
        [NoteProperty.Meter] = "Time signature",
        [NoteProperty.DrumPiece] = "Drum",
    };

    public static string NameOf(NoteProperty property) => Names[property];

    /// <summary>"Note before: String" for a rule about a neighbour.</summary>
    public static string NameOf(CountRule rule) => rule.NoteOffset switch
    {
        < 0 => "Note before: " + NameOf(rule.Property),
        > 0 => "Note after: " + NameOf(rule.Property),
        _ => NameOf(rule.Property),
    };

    public static string ValueOf(NoteProperty property, int value, NoteTableSong song, CountGrouping grouping = CountGrouping.None, bool useFlats = false)
    {
        if (value == NoteTable.None)
        {
            return "";
        }

        return property switch
        {
            NoteProperty.Length => LengthText(value),
            NoteProperty.Pitch => KeyNames.PitchClassName(value % MusicLimits.SemitonesPerOctave, useFlats) + Number((value / MusicLimits.SemitonesPerOctave) - 1),
            NoteProperty.NoteName or NoteProperty.ChordRoot => KeyNames.PitchClassName(value, useFlats),
            NoteProperty.Interval => value.ToString("+0;-0;0", CultureInfo.InvariantCulture),
            NoteProperty.ScaleStep => value == 0 ? "Not in the scale" : Number(value),
            NoteProperty.ChordKind => NoteTable.ChordKinds[value].Name,
            // Counted in quarter notes from 1, as the beats of 4/4 are.
            NoteProperty.PlaceInBar => (1 + (value / QuarterTicks)).ToString("0.##", CultureInfo.InvariantCulture),
            NoteProperty.IsTriplet => value == 0 ? "Straight" : "Triplet",
            NoteProperty.Loudness when grouping == CountGrouping.LoudnessMark => LoudnessMarks[CountGroups.MarkOf(value)],
            NoteProperty.Technique => TechniqueText(value),
            NoteProperty.Track => song.TrackNames[value],
            NoteProperty.Bar => Number(value + 1),
            NoteProperty.Section => song.SectionNames[value],
            NoteProperty.Tempo when CountGroups.SizeOf(grouping) is var size and > 1 => $"{Number(value)} to {Number(value + size - 1)}",
            NoteProperty.Meter => $"{NoteTable.MeterOf(value).Beats}/{NoteTable.MeterOf(value).Unit}",
            NoteProperty.DrumPiece => DrumKit.NameOf(value),
            _ => Number(value),
        };
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string LengthText(int ticks)
    {
        for (int halving = 0; halving < NoteValueNames.Length; halving++)
        {
            int plain = CountGroups.WholeTicks >> halving;
            if (ticks == plain)
            {
                return NoteValueNames[halving];
            }

            if (ticks == CountGroups.Dotted(plain))
            {
                return NoteValueNames[halving] + " dotted";
            }

            if (ticks == CountGroups.Triplet(plain))
            {
                return NoteValueNames[halving] + " triplet";
            }
        }

        return $"{Number(ticks)} ticks";
    }

    private static string TechniqueText(int flags)
    {
        var names = SelectBy.Techniques.Where(entry => (flags & (int)entry.Technique) != 0).Select(entry => entry.Name).ToList();
        return names.Count == 0 ? "Plain" : string.Join(", ", names);
    }
}
