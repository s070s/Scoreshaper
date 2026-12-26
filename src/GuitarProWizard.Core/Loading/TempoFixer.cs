using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some files carry a tempo mark of 0 BPM. At tempo 0 time stands still, so alphaTab's MIDI writer splits each bend
/// into millions of steps (seen: a 343 MB MIDI file that took minutes to write). Such marks are removed, so the tempo
/// before them simply carries on.
/// </summary>
/// <remarks>
/// alphaTab marks every tempo change of a Guitar Pro 3 to 5 file as gradual, so a saved file would slide from tempo to tempo. Only a Guitar Pro 6 to 8
/// file says truly whether a change is gradual.
/// </remarks>
public static class TempoFixer
{
    private const double LowestRealTempo = 1;

    /// <summary>Makes every tempo change a jump, except in a Guitar Pro 6 to 8 file, and leaves one mark at each place of a Guitar Pro 3 to 5 file.</summary>
    public static void MakeOldMarksJumps(Score score, byte[] fileBytes)
    {
        if (FileSignatures.IsGuitarPro6To8(fileBytes))
        {
            return;
        }

        var onBars = score.MasterBars.SelectMany(masterBar => masterBar.TempoAutomations);
        var onBeats = Building.ScoreFacts.AllBeats(score).SelectMany(beat => beat.Automations).Where(mark => mark.Type == AutomationType.Tempo);
        foreach (var mark in onBars.Concat(onBeats))
        {
            mark.IsLinear = false;
        }

        if (FileSignatures.OldGuitarProVersion(fileBytes) is >= 3 and <= 5)
        {
            KeepOneMarkAtEachPlace(score);
        }
    }

    private static void KeepOneMarkAtEachPlace(Score score)
    {
        if (score.MasterBars.Count > 0)
        {
            RemoveRepeatedStartTempo(score.MasterBars[0].TempoAutomations);
        }

        foreach (var marks in score.MasterBars.Select(bar => bar.TempoAutomations).Where(marks => marks.Count > 1))
        {
            KeepLastOfEachPlace(marks);
        }
    }

    // alphaTab adds the start tempo of the song a second time, behind the change on the first beat that replaces it.
    private static void RemoveRepeatedStartTempo(IList<Automation> marks)
    {
        var atStart = marks.Where(mark => mark.RatioPosition == 0).ToList();
        if (atStart.Count < 3)
        {
            return;
        }

        var last = atStart[^1];
        // A repeat has another mark between it and the one it repeats.
        if (atStart.Take(atStart.Count - 2).Any(earlier => earlier.Value == last.Value))
        {
            marks.Remove(last);
        }
    }

    private static void KeepLastOfEachPlace(IList<Automation> marks)
    {
        foreach (var samePlace in marks.GroupBy(mark => mark.RatioPosition).ToList())
        {
            var kept = samePlace.Last();
            // The words of the start tempo stand on alphaTab's first mark.
            if (string.IsNullOrEmpty(kept.Text))
            {
                kept.Text = samePlace.Select(mark => mark.Text).FirstOrDefault(text => !string.IsNullOrEmpty(text)) ?? "";
            }

            foreach (var replaced in samePlace.SkipLast(1))
            {
                marks.Remove(replaced);
            }
        }
    }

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
