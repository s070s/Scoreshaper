using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>Bar-level facts from the score's master bars (0-based Index = source bar index).</summary>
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
    bool IsAnacrusis);

public static class BarInfoReader
{
    public static IReadOnlyList<BarInfo> Read(Score score)
    {
        var bars = new List<BarInfo>(score.MasterBars.Count);
        double tempo = score.Tempo;
        MasterBar? previous = null;
        foreach (var masterBar in score.MasterBars)
        {
            bool tempoChange = masterBar.TempoAutomations.Count > 0 && previous != null;
            if (masterBar.TempoAutomations.Count > 0)
            {
                tempo = masterBar.TempoAutomations[0].Value;
            }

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
                tempo,
                masterBar.IsAnacrusis));
            previous = masterBar;
        }

        return bars;
    }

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
