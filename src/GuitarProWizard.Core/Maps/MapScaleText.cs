using System.Globalization;
using System.Text.RegularExpressions;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// A scale as the text that is kept in the song. A built-in scale is its root and name ("E Lydian"); a scale of My scales has its notes too
/// ("E My scale: E F# G# B"), so a PC that does not know it can still read it. A change that no beat starts on names its beat: "E Lydian (beat 3)".
/// </summary>
public static partial class MapScaleText
{
    private const string NotesStart = ": ";
    private const int FewestNotes = 2;
    private const int OctaveForParsing = 4;

    [GeneratedRegex(@"^(?<root>[A-G][#b]?) (?<scale>.*\S)$", RegexOptions.CultureInvariant)]
    private static partial Regex ScalePattern();

    /// <summary>The text of the scale; <paramref name="beat"/> (1 = the first beat of the bar) is written when the scale does not start with the beat that carries it.</summary>
    public static string Format(ScaleChoice choice, double? beat = null)
    {
        string root = MapKeySignature.RootName(choice);
        bool isBuiltIn = ScaleTable.Find(choice.Scale.Name) is { } known && known.Mask == choice.Scale.Mask;
        string scale = isBuiltIn
            ? $"{root} {choice.Scale.Name}"
            // The bar sign stands between two texts of one beat, so a name cannot keep it.
            : $"{root} {choice.Scale.Name.Replace('|', '/')}{NotesStart}{NotesOf(choice)}";
        return scale + MapBeatText.Format(beat);
    }

    /// <summary>The scale a text says and the beat it names (null when it names none); null when the text is no scale. Built-in names count only as ScoreShaper writes them.</summary>
    public static (ScaleChoice Choice, double? Beat)? Parse(string? text)
    {
        var (scaleText, beat) = MapBeatText.Split(text ?? "");
        var match = ScalePattern().Match(scaleText);
        if (!match.Success || PitchClassOf(match.Groups["root"].Value) is not { } root)
        {
            return null;
        }

        string rest = match.Groups["scale"].Value;
        var scale = ScaleTable.All.FirstOrDefault(known => known.Name == rest) ?? OwnScale(rest, root);
        return scale is null ? null : (new ScaleChoice(scale, root), beat);
    }

    /// <summary>A scale with its notes, lowest first: they start with the root, rise and stay inside one octave.</summary>
    private static Scale? OwnScale(string text, int root)
    {
        int colon = text.LastIndexOf(NotesStart, StringComparison.Ordinal);
        if (colon <= 0)
        {
            return null;
        }

        var steps = text[(colon + NotesStart.Length)..].Split(' ')
            .Select(note => PitchClassOf(note) is { } pitchClass ? KeyNames.Modulo(pitchClass - root, MusicLimits.SemitonesPerOctave) : -1).ToList();
        bool isRising = steps.Zip(steps.Skip(1), (lower, higher) => lower < higher).All(rises => rises);
        bool isScale = steps.Count >= FewestNotes && steps[0] == 0 && isRising;
        return isScale ? new Scale(text[..colon], CustomScaleStore.MaskOf(steps)) : null;
    }

    private static string NotesOf(ScaleChoice choice)
    {
        bool useFlats = MapKeySignature.UseFlats(choice);
        return string.Join(" ", choice.Scale.Intervals.Select(step => KeyNames.PitchClassName(choice.Root + step, useFlats)));
    }

    private static int? PitchClassOf(string note)
    {
        // Without this an octave could stand in the text too ("E4").
        bool isName = note.Length is 1 or 2 && !char.IsDigit(note[^1]);
        return isName && NoteNames.TryParse(note + OctaveForParsing, out int pitch) ? KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave) : null;
    }
}

/// <summary>The end of a text that says at which beat of its bar an entry of the map starts: " (beat 3)" or " (beat 3.5)", counted in beats of the time signature from 1.</summary>
internal static partial class MapBeatText
{
    // Four decimals find every tick again: a half note has 1,920.
    private const string NumberFormat = "0.####";

    [GeneratedRegex(@"^(?<text>.+) \(beat (?<beat>[0-9]{1,4}(?:\.[0-9]{1,4})?)\)$", RegexOptions.CultureInvariant)]
    private static partial Regex BeatPattern();

    public static string Format(double? beat) => beat is { } number ? $" (beat {number.ToString(NumberFormat, CultureInfo.InvariantCulture)})" : "";

    public static (string Text, double? Beat) Split(string text)
    {
        var match = BeatPattern().Match(text);
        return match.Success
            ? (match.Groups["text"].Value, double.Parse(match.Groups["beat"].Value, CultureInfo.InvariantCulture))
            : (text, null);
    }
}
