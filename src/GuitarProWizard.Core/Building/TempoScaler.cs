using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Practice speeds (spec "Practice speeds"): every tempo of a part is multiplied by a percentage. Tempo marks sit on
/// master bars and, for some file types, also on beats; both are changed, each mark once.
/// </summary>
public static class TempoScaler
{
    private const double FullSpeed = 100;
    private const int TempoDecimals = 2;

    /// <summary>A MIDI file holds the length of a quarter note in three bytes of microseconds, so no tempo below this can be written.</summary>
    public const double LowestMidiTempo = 3.58;

    /// <summary>Runs the action with every tempo at the given percent, then puts the exact old tempos back.</summary>
    public static void WithSpeed(Score score, int percent, Action action)
    {
        if (percent == (int)FullSpeed)
        {
            action();
            return;
        }

        // The song's tempo is read from its first tempo mark; a part without one gets a mark for the change.
        var addedMark = AddStartMarkIfMissing(score.MasterBars[0], score.Tempo);
        var marks = TempoMarks(score, 0, score.MasterBars.Count);
        var oldValues = marks.Select(mark => mark.Value).ToList();
        try
        {
            marks.ForEach(mark => mark.Value = Scaled(mark.Value, percent));
            action();
        }
        finally
        {
            for (int index = 0; index < marks.Count; index++)
            {
                marks[index].Value = oldValues[index];
            }

            if (addedMark != null)
            {
                score.MasterBars[0].TempoAutomations.Remove(addedMark);
            }
        }
    }

    /// <summary>Adds a tempo mark at the bar's start when it has none there; returns the added mark or null.</summary>
    private static Automation? AddStartMarkIfMissing(MasterBar masterBar, double tempo)
    {
        if (BarInfoReader.TempoSetAtStart(masterBar) != null)
        {
            return null;
        }

        var mark = new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0, IsLinear = false };
        masterBar.TempoAutomations.Insert(0, mark);
        return mark;
    }

    /// <summary>
    /// A speed-up file holds the part once per speed, slowest first (barsPerRound bars each). Each round starts with a
    /// tempo mark, and every tempo in the round is set to that round's speed.
    /// </summary>
    public static void ApplyRounds(Score score, int barsPerRound, IReadOnlyList<int> speeds)
    {
        double partTempo = BarInfoReader.TempoSetAtStart(score.MasterBars[0]) ?? score.Tempo;
        for (int round = 0; round < speeds.Count; round++)
        {
            int firstBar = round * barsPerRound;
            AddStartMarkIfMissing(score.MasterBars[firstBar], partTempo);
            foreach (var mark in TempoMarks(score, firstBar, barsPerRound))
            {
                mark.Value = Scaled(mark.Value, speeds[round]);
            }
        }
    }

    /// <summary>A tempo at a percent of its speed, rounded the same way for every file kind (also used for the practice MIDI).</summary>
    internal static double Scaled(double tempo, int percent) => Math.Max(LowestMidiTempo, Unlimited(tempo, percent));

    private static double Unlimited(double tempo, int percent) => Math.Round(tempo * percent / FullSpeed, TempoDecimals);

    /// <summary>True when a tempo of the part at this percent, also one slowed by a fermata, is held at <see cref="LowestMidiTempo"/>.</summary>
    public static bool IsHeldAtLimit(Score score, int percent)
    {
        double tempo = score.Tempo;
        foreach (var masterBar in score.MasterBars)
        {
            double inForce = BarInfoReader.TempoSetAtStart(masterBar) ?? tempo;
            var marks = masterBar.TempoAutomations.Select(mark => (double)mark.Value).ToList();
            double slowest = marks.Append(inForce).Min();
            if (Unlimited(slowest, percent) / (1 + LongestFermata(masterBar)) < LowestMidiTempo)
            {
                return true;
            }

            tempo = marks.Count > 0 ? marks[^1] : inForce;
        }

        return false;
    }

    private static double LongestFermata(MasterBar masterBar) =>
        masterBar.Fermata is { } fermatas ? fermatas.Keys().Select(offset => (double)fermatas.Get(offset)!.Length).DefaultIfEmpty(0).Max() : 0;

    /// <summary>Every tempo mark in the bars, each object once.</summary>
    private static List<Automation> TempoMarks(Score score, int firstBar, int barCount)
    {
        var marks = new List<Automation>();
        var seen = new HashSet<Automation>(ReferenceEqualityComparer.Instance);
        for (int barIndex = firstBar; barIndex < firstBar + barCount && barIndex < score.MasterBars.Count; barIndex++)
        {
            marks.AddRange(score.MasterBars[barIndex].TempoAutomations.Where(seen.Add));
            var beats = score.Tracks.SelectMany(track => track.Staves)
                .Where(staff => barIndex < staff.Bars.Count)
                .SelectMany(staff => staff.Bars[barIndex].Voices)
                .SelectMany(voice => voice.Beats);
            foreach (var beat in beats)
            {
                marks.AddRange(beat.Automations.Where(automation => automation.Type == AutomationType.Tempo && seen.Add(automation)));
            }
        }

        return marks;
    }
}
