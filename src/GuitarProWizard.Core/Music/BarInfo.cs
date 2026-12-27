using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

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
    bool IsTempoGradual = false,
    bool ReturnAfterOddBar = false,
    string? MarkerLetter = null);

public static class BarInfoReader
{
    // A pickup whose signature turns up again later: the bars 2 to 5 agree, and fewer than one in ten later bars have it.
    private const int SettledBars = 4;
    private const int FewestSettledBars = 2;
    private const int RarelyOneIn = 10;

    public static IReadOnlyList<BarInfo> Read(Score score)
    {
        var bars = new List<BarInfo>(score.MasterBars.Count);
        double tempo = score.Tempo;
        var curve = new TempoCurve(score);
        MasterBar? previous = null;
        foreach (var masterBar in score.MasterBars)
        {
            // Only a new tempo at the bar line counts: a change inside the bar is no new part, and a file that repeats "120 BPM" keeps the same tempo.
            double tempoBefore = tempo;
            bool tempoChange = previous != null && TempoSetAtStart(masterBar) is { } newTempo && newTempo != tempoBefore;
            double barStart = curve.BarStart((int)masterBar.Index);
            double tempoAtStart = TempoSetAtStart(masterBar) ?? (curve.HasGradualChange ? curve.At(barStart) : tempo);
            tempo = TempoAtEnd(masterBar) ?? tempo;

            bool keyChange = previous != null
                && (previous.KeySignature != masterBar.KeySignature || previous.KeySignatureType != masterBar.KeySignatureType);
            int index = (int)masterBar.Index;
            bool isNewTime = previous != null && !HasSameTime(previous, masterBar);
            bool isWayBack = IsWayBackAfterOddBar(score, index);
            // One odd bar at the end of a phrase is no new part; the bar behind it is where the next one begins.
            bool timeChange = isNewTime && !isWayBack && KeepsItsTime(score, index);
            bool returnAfterOddBar = isWayBack && index + 1 < score.MasterBars.Count && KeepsItsTime(score, index);
            bars.Add(new BarInfo(
                (int)masterBar.Index,
                masterBar.Section == null ? null : Editing.SectionMarker.TitleOf(masterBar.Section),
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
                curve.IsGradualAt(barStart),
                returnAfterOddBar,
                masterBar.Section?.Marker));
            previous = masterBar;
        }

        return bars;
    }

    private static bool HasSameTime(MasterBar first, MasterBar second) =>
        first.TimeSignatureNumerator == second.TimeSignatureNumerator && first.TimeSignatureDenominator == second.TimeSignatureDenominator;

    /// <summary>True when the bar's time signature lasts for two bars at least, or the bar is the last one of the song.</summary>
    private static bool KeepsItsTime(Score score, int index) =>
        index + 1 >= score.MasterBars.Count || HasSameTime(score.MasterBars[index], score.MasterBars[index + 1]);

    /// <summary>True when the bar has the time signature again that one other bar before it broke off.</summary>
    private static bool IsWayBackAfterOddBar(Score score, int index) =>
        index >= 2 && !HasSameTime(score.MasterBars[index - 1], score.MasterBars[index]) && HasSameTime(score.MasterBars[index - 2], score.MasterBars[index]);

    /// <summary>
    /// A first bar that is shorter than the second one (a 1/4 bar before 4/4 bars) is a pickup, flagged or not, when its time
    /// signature does not come back, or comes back only here and there after the song has settled on another one. A song that
    /// keeps coming back to it (7/8 and 4/4 alternating) simply changes meter.
    /// </summary>
    internal static bool IsShortFirstBar(Score score, MasterBar masterBar)
    {
        if (masterBar.Index != 0 || score.MasterBars.Count < 2 || masterBar.CalculateDuration() >= score.MasterBars[1].CalculateDuration())
        {
            return false;
        }

        var laterBars = score.MasterBars.Skip(1).ToList();
        int comebacks = laterBars.Count(other => HasSameTime(other, masterBar));
        return comebacks == 0 || (SettlesOnOneTime(laterBars) && comebacks * RarelyOneIn < laterBars.Count);
    }

    /// <summary>True when the bars right after the first one, two at least, all have one time signature.</summary>
    private static bool SettlesOnOneTime(List<MasterBar> laterBars)
    {
        var opening = laterBars.Take(SettledBars).ToList();
        return opening.Count >= FewestSettledBars && opening.All(bar => HasSameTime(bar, opening[0]));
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
        // An opened song keeps the line in the flag of the song's bar only.
        bool previousHasTheFlag = barIndex > 0 && SetBarlineCommand.IsDouble(score.MasterBars[barIndex - 1]);
        return startsDouble || previousEndsDouble || previousHasTheFlag;
    }
}
