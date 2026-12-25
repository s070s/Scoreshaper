using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Bar-level facts from the score's master bars (0-based Index = source bar index; Tempo = tempo when the bar starts; IsTempoGradual = the bar starts inside a
/// gradual tempo change).
/// </summary>
public sealed record BarInfo(
    int Index,
    string? Marker,
    bool IsRepeatStart,
    bool IsRepeatEnd,
    int RepeatCount,
    int AlternateEndings,
    bool IsDoubleBar,
    bool KeyChange,
    bool TimeChange,
    bool TempoChange,
    double Tempo,
    bool IsAnacrusis,
    bool IsTempoGradual = false);

public static class BarInfoReader
{
    public static IReadOnlyList<BarInfo> Read(Score score)
    {
        var bars = new List<BarInfo>(score.MasterBars.Count);
        double tempo = score.Tempo;
        var curve = new TempoCurve(score);
        MasterBar? previous = null;
        foreach (var masterBar in score.MasterBars)
        {
            // Only a real change counts: a file that repeats "120 BPM" at a bar keeps the same tempo there.
            double tempoBefore = tempo;
            bool tempoChange = previous != null && masterBar.TempoAutomations.Any(automation => automation.Value != tempoBefore);
            double barStart = curve.BarStart((int)masterBar.Index);
            double tempoAtStart = TempoSetAtStart(masterBar) ?? (curve.HasGradualChange ? curve.At(barStart) : tempo);
            tempo = TempoAtEnd(masterBar) ?? tempo;

            bool keyChange = previous != null
                && (previous.KeySignature != masterBar.KeySignature || previous.KeySignatureType != masterBar.KeySignatureType);
            bool timeChange = previous != null
                && (previous.TimeSignatureNumerator != masterBar.TimeSignatureNumerator
                    || previous.TimeSignatureDenominator != masterBar.TimeSignatureDenominator);
            string? marker = masterBar.Section?.Text;
            if (string.IsNullOrWhiteSpace(marker))
            {
                marker = masterBar.Section?.Marker;
            }

            bars.Add(new BarInfo(
                (int)masterBar.Index,
                masterBar.Section == null ? null : (marker ?? "").Trim(),
                masterBar.IsRepeatStart,
                masterBar.IsRepeatEnd,
                (int)masterBar.RepeatCount,
                (int)masterBar.AlternateEndings,
                IsDoubleBar(score, (int)masterBar.Index),
                keyChange,
                timeChange,
                tempoChange,
                tempoAtStart,
                masterBar.IsAnacrusis || IsShortFirstBar(score, masterBar),
                curve.IsGradualAt(barStart)));
            previous = masterBar;
        }

        return bars;
    }

    /// <summary>
    /// A first bar that is shorter than the second one (a 1/4 bar before 4/4 bars) is a pickup, flagged or not. A song
    /// that comes back to the first bar's time signature (7/8 and 4/4 alternating) simply changes meter.
    /// </summary>
    private static bool IsShortFirstBar(Score score, MasterBar masterBar)
    {
        if (masterBar.Index != 0 || score.MasterBars.Count < 2 || masterBar.CalculateDuration() >= score.MasterBars[1].CalculateDuration())
        {
            return false;
        }

        return !score.MasterBars.Skip(1).Any(other =>
            other.TimeSignatureNumerator == masterBar.TimeSignatureNumerator && other.TimeSignatureDenominator == masterBar.TimeSignatureDenominator);
    }

    /// <summary>The tempo a bar sets right at its start, or null when it starts with the tempo before it.</summary>
    public static double? TempoSetAtStart(MasterBar masterBar) =>
        masterBar.TempoAutomations
            .Where(automation => automation.RatioPosition <= 0)
            .Select(automation => (double?)automation.Value)
            .LastOrDefault();

    /// <summary>The bar's last tempo change, which the next bar starts with; null when the bar has none.</summary>
    public static double? TempoAtEnd(MasterBar masterBar) =>
        // Of several marks at one place the last one counts, as it does when the song plays.
        masterBar.TempoAutomations.OrderBy(automation => automation.RatioPosition).LastOrDefault()?.Value;

    /// <summary>A double bar line on the first staff, at the end of the previous bar or start of this one.</summary>
    private static bool IsDoubleBar(Score score, int barIndex)
    {
        if (score.Tracks.Count == 0 || score.Tracks[0].Staves.Count == 0)
        {
            return false;
        }

        var staffBars = score.Tracks[0].Staves[0].Bars;
        bool startsDouble = barIndex < staffBars.Count && staffBars[barIndex].BarLineLeft == BarLineStyle.LightLight;
        bool previousEndsDouble = barIndex > 0 && barIndex - 1 < staffBars.Count
            && staffBars[barIndex - 1].BarLineRight == BarLineStyle.LightLight;
        return startsDouble || previousEndsDouble;
    }
}
