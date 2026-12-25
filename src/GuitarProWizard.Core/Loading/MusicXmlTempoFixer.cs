using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The tempo marks of a MusicXML song, worked out from the file itself and put in place of alphaTab's: its reader passes over the dot of a beat unit, turns the factor of
/// every unit but the quarter upside down, misplaces a mark with an offset and reads a tempo that stands straight in a bar as a volume.
/// </summary>
public static partial class MusicXmlTempoFixer
{
    private const double DefaultTempo = 120;
    private const double OneDot = 1.5;
    private const double TwoDots = 1.75;

    private static readonly Dictionary<string, double> QuartersOfUnit = new()
    {
        ["long"] = 16,
        ["breve"] = 8,
        ["whole"] = 4,
        ["half"] = 2,
        ["quarter"] = 1,
        ["eighth"] = 0.5,
        ["16th"] = 0.25,
        ["32nd"] = 0.125,
        ["64th"] = 0.0625,
        ["128th"] = 0.03125,
        ["256th"] = 0.015625,
    };

    /// <summary>One tempo the file states: where, how fast, whether a sound element gives it, whether a mark is printed and whether it has a mark at all.</summary>
    private sealed record FileTempo(int Bar, int Ticks, double Bpm, bool IsFromSound, bool IsPrinted, bool HasMetronome);

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex FirstNumber();

    public static void Fix(Score score, XDocument document)
    {
        var tempos = MusicXmlFile.Parts(document)
            .SelectMany(MusicXmlFile.Directions)
            .Where(direction => direction.Bar < score.MasterBars.Count)
            .Select(direction => ReadTempo(score, direction))
            .OfType<FileTempo>()
            .ToList();
        RemoveReadTempos(score);
        AddTempos(score, OnePerPlace(tempos));
        AddStartTempo(score);
    }

    private static FileTempo? ReadTempo(Score score, MusicXmlDirection direction)
    {
        var element = direction.Element;
        bool isSoundAlone = element.Name.LocalName == "sound";
        double? sound = SoundTempo(isSoundAlone ? element : MusicXmlFile.Child(element, "sound"));
        var metronome = isSoundAlone ? null : MusicXmlFile.Named(element.Elements(), "direction-type").Elements()
            .FirstOrDefault(child => child.Name.LocalName == "metronome");
        double? mark = metronome is null ? null : MetronomeTempo(metronome);
        if ((sound ?? mark) is not { } bpm)
        {
            return null;
        }

        double ticks = direction.Ticks;
        if (MusicXmlFile.Child(element, "offset") is { } offset && offset.Attribute("sound")?.Value == "yes")
        {
            ticks += MusicXmlFile.Value(element, "offset") * direction.TicksPerDivision;
        }

        double barTicks = score.MasterBars[direction.Bar].CalculateDuration(respectAnacrusis: false);
        bool isPrinted = mark is not null && metronome!.Attribute("print-object")?.Value != "no";
        int place = (int)Math.Round(Math.Clamp(ticks, 0, barTicks));
        return new FileTempo(direction.Bar, place, bpm, sound is not null, isPrinted, metronome is not null);
    }

    private static double? SoundTempo(XElement? sound) =>
        double.TryParse(sound?.Attribute("tempo")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double tempo) && tempo > 0 ? tempo : null;

    /// <summary>The quarter notes a minute of a printed mark; a per-minute text such as "c. 72" or "72-80" gives its first number.</summary>
    private static double? MetronomeTempo(XElement metronome)
    {
        string unit = MusicXmlFile.Child(metronome, "beat-unit")?.Value.Trim() ?? "";
        var number = FirstNumber().Match(MusicXmlFile.Child(metronome, "per-minute")?.Value ?? "");
        if (!QuartersOfUnit.TryGetValue(unit, out double quarters) || !number.Success)
        {
            return null;
        }

        int dots = MusicXmlFile.Named(metronome.Elements(), "beat-unit-dot").Count();
        double dotFactor = dots == 0 ? 1 : dots == 1 ? OneDot : TwoDots;
        double tempo = double.Parse(number.Value, CultureInfo.InvariantCulture) * quarters * dotFactor;
        return tempo > 0 ? tempo : null;
    }

    /// <summary>One tempo for each place, in the order of the music: the number of a sound element counts before that of a printed mark.</summary>
    private static List<FileTempo> OnePerPlace(List<FileTempo> tempos) => tempos
        .GroupBy(tempo => (tempo.Bar, tempo.Ticks))
        .OrderBy(place => place.Key)
        .Select(place => (place.LastOrDefault(tempo => tempo.IsFromSound) ?? place.Last()) with
        {
            IsPrinted = place.Any(tempo => tempo.IsPrinted),
            HasMetronome = place.Any(tempo => tempo.HasMetronome),
        })
        .ToList();

    private static void RemoveReadTempos(Score score)
    {
        foreach (var masterBar in score.MasterBars)
        {
            masterBar.TempoAutomations.Clear();
        }

        // alphaTab hangs a tempo that stands straight in a bar on the next beat.
        foreach (var beat in Building.ScoreFacts.AllBeats(score))
        {
            foreach (var automation in beat.Automations.Where(automation => automation.Type == AutomationType.Tempo).ToList())
            {
                beat.Automations.Remove(automation);
            }
        }
    }

    private static void AddTempos(Score score, List<FileTempo> tempos)
    {
        bool isNothingPrinted = !tempos.Exists(tempo => tempo.IsPrinted);
        for (int index = 0; index < tempos.Count; index++)
        {
            var tempo = tempos[index];
            // A tempo that only a sound element gives is hidden, but a song without any printed tempo shows its first one.
            bool isFirstAndAlone = index == 0 && isNothingPrinted && !tempo.HasMetronome;
            var masterBar = score.MasterBars[tempo.Bar];
            double place = tempo.Ticks / masterBar.CalculateDuration(respectAnacrusis: false);
            masterBar.TempoAutomations.Add(Mark(tempo.Bpm, place, tempo.IsPrinted || isFirstAndAlone));
        }
    }

    /// <summary>As alphaTab does, a song without a tempo at the start of its first bar gets a hidden one there.</summary>
    private static void AddStartTempo(Score score)
    {
        if (score.MasterBars.Count == 0 || score.MasterBars[0].TempoAutomations.Any(mark => mark.RatioPosition == 0))
        {
            return;
        }

        var marks = score.MasterBars[0].TempoAutomations;
        marks.Insert(0, Mark(marks.Count > 0 ? marks[0].Value : DefaultTempo, 0, isVisible: false));
    }

    private static Automation Mark(double bpm, double place, bool isVisible) =>
        new() { Type = AutomationType.Tempo, Value = bpm, RatioPosition = place, IsVisible = isVisible, IsLinear = false };
}
