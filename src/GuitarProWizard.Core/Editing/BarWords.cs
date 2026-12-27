using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>What is written at a bar and begins or ends at a beat of it, as a screen reader says it after the bar number.</summary>
public static class BarWords
{
    // A tempo mark's place and a beat's start are both fractions of the bar; this takes their rounding away.
    private const double PlaceTolerance = 0.001;

    /// <summary>Empty for a beat where nothing begins or ends, so its sentence stays as it was.</summary>
    public static IReadOnlyList<string> At(Score score, Beat beat)
    {
        var bar = beat.Voice.Bar.MasterBar;
        var words = new List<string>();
        bool isFirstBeat = beat.Index == 0;
        if (isFirstBeat)
        {
            AddSignsTimeAndKey(words, score, bar);
        }

        AddTempoWords(words, score, beat);
        if (isFirstBeat)
        {
            AddRepeatStartAndEnding(words, score, bar);
        }

        if (beat.Index == beat.Voice.Beats.Count - 1)
        {
            AddEndOfBarWords(words, bar);
        }

        return words;
    }

    // A jump is played after its bar, so it is said at the end of it.
    private static void AddEndOfBarWords(List<string> words, MasterBar bar)
    {
        if (bar.IsRepeatEnd)
        {
            words.Add("repeat end");
        }

        words.AddRange(DirectionWords(bar, JumpCheck.Instructions));
    }

    private static IEnumerable<string> DirectionWords(MasterBar bar, IEnumerable<Direction> kinds) =>
        kinds.Where(kind => bar.Directions?.Has(kind) == true).Select(JumpCheck.Words);

    private static void AddSignsTimeAndKey(List<string> words, Score score, MasterBar bar)
    {
        string section = SectionMarker.Of(bar).Title;
        if (section.Length > 0)
        {
            words.Add(section);
        }

        words.AddRange(DirectionWords(bar, JumpCheck.Targets));
        if (bar.Index == 0)
        {
            return;
        }

        var previous = score.MasterBars[(int)bar.Index - 1];
        if (bar.TimeSignatureNumerator != previous.TimeSignatureNumerator || bar.TimeSignatureDenominator != previous.TimeSignatureDenominator)
        {
            words.Add($"{bar.TimeSignatureNumerator}/{bar.TimeSignatureDenominator}");
        }

        if (bar.KeySignature != previous.KeySignature || bar.KeySignatureType != previous.KeySignatureType)
        {
            words.Add($"key {KeyPick.Of((int)bar.KeySignature, bar.KeySignatureType == KeySignatureType.Minor)}");
        }
    }

    private static void AddRepeatStartAndEnding(List<string> words, Score score, MasterBar bar)
    {
        if (bar.IsRepeatStart)
        {
            words.Add("repeat start");
        }

        int endings = (int)bar.AlternateEndings;
        int before = bar.Index == 0 ? 0 : (int)score.MasterBars[(int)bar.Index - 1].AlternateEndings;
        if (endings != 0 && endings != before)
        {
            var numbers = Enumerable.Range(0, 32).Where(number => (endings & (1 << number)) != 0).Select(number => (number + 1).ToString(CultureInfo.InvariantCulture));
            words.Add($"ending {string.Join(" and ", numbers)}");
        }
    }

    /// <summary>
    /// Each tempo change of the bar is said on the first beat that starts at or after its place; one that no beat starts after is said on the
    /// last beat. A mark that keeps the tempo already there is left out.
    /// </summary>
    private static void AddTempoWords(List<string> words, Score score, Beat beat)
    {
        var bar = beat.Voice.Bar.MasterBar;
        if (bar.TempoAutomations.Count == 0)
        {
            return;
        }

        double length = bar.CalculateDuration();
        double start = beat.DisplayStart / length;
        double previousStart = beat.Index == 0 ? double.NegativeInfinity : beat.Voice.Beats[(int)beat.Index - 1].DisplayStart / length;
        bool isLastBeat = beat.Index == beat.Voice.Beats.Count - 1;
        double tempo = bar.Index == 0 ? score.Tempo : RollPlayLine.TempoAt(score, (int)bar.Index - 1);
        foreach (var mark in bar.TempoAutomations.OrderBy(mark => mark.RatioPosition))
        {
            if (mark.Value == tempo)
            {
                continue;
            }

            tempo = mark.Value;
            string number = Math.Round(tempo).ToString(CultureInfo.InvariantCulture);
            double place = mark.RatioPosition;
            if (place <= start + PlaceTolerance && place > previousStart + PlaceTolerance)
            {
                words.Add($"tempo {number}");
            }
            else if (isLastBeat && place > start + PlaceTolerance)
            {
                words.Add($"tempo changes to {number} during this beat");
            }
        }
    }
}
