using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>Asked where a person sets a tempo: setting the one the bar has already would only add an empty undo step.</summary>
public static class TempoAlready
{
    private const double SamePlace = 1e-9;

    /// <summary>A mark that is drawn, at this place of the bar, with this value and no gradual change (a new song has a hidden mark, which does not count).</summary>
    public static bool IsThere(Score score, int bar, double tempo, double ratioPosition = 0) =>
        bar >= 0 && bar < score.MasterBars.Count && score.MasterBars[bar].TempoAutomations.Any(mark =>
            mark.IsVisible && !mark.IsLinear && mark.Value == tempo && Math.Abs(mark.RatioPosition - ratioPosition) < SamePlace);

    public static EditResult Refusal(int bar) => EditResult.Refused($"Bar {bar + 1} has this tempo already.");

    /// <summary>For the taps of the piano roll: <paramref name="apply"/> sets the tempo, unless the bar has it already.</summary>
    public static EditResult Unless(Score score, int bar, double tempo, Action<TempoCommand> apply)
    {
        if (IsThere(score, bar, tempo))
        {
            return Refusal(bar);
        }

        // A tap changes its own bar only, so the message says where the old tempo returns.
        string comesBack = TempoRepeats.ComeBackSentence(score, bar, tempo);
        apply(new TempoCommand(bar, tempo));
        return EditResult.Done([]) with { Message = comesBack };
    }
}
