using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some files carry a tempo mark of 0 BPM. At tempo 0 time stands still, so alphaTab's MIDI writer splits each bend
/// into millions of steps (seen: a 343 MB MIDI file that took minutes to write). Such marks are removed, so the tempo
/// before them simply carries on.
/// </summary>
public static class TempoFixer
{
    private const double LowestRealTempo = 1;

    /// <summary>Removes broken tempo marks and returns one warning per fixed bar (empty when nothing was wrong).</summary>
    public static List<string> RemoveBrokenTempos(Score score)
    {
        var warnings = new List<string>();
        foreach (var masterBar in score.MasterBars)
        {
            var broken = masterBar.TempoAutomations.Where(tempo => tempo.Value < LowestRealTempo).ToList();
            foreach (var tempo in broken)
            {
                masterBar.TempoAutomations.Remove(tempo);
                warnings.Add($"Bar {masterBar.Index + 1}: a tempo of {tempo.Value} BPM was ignored.");
            }
        }

        return warnings;
    }
}
