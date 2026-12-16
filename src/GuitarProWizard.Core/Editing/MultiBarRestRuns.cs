using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Which bars alphaTab draws as one multi-bar rest (View menu, Multi-bar rests): two or more bars in a row that hold only rests in every shown track. A run breaks at a
/// bar with a marker (section name), a time signature, key signature or tempo change, a repeat, an ending, a fermata, a jump sign, a free-time bar or a pickup bar.
/// alphaTab keeps this rule inside itself, so it is repeated here (the same steps, the same order) to know which bars a drawn multi-bar rest covers and which run the
/// cursor is in. Nothing in the song changes.
/// </summary>
public static class MultiBarRestRuns
{
    /// <summary>Every run of two or more bars drawn as one multi-bar rest when the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> are drawn, by the first and last bar of the run.</summary>
    public static List<(int First, int Last)> Runs(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar)
    {
        var runs = new List<(int First, int Last)>();
        double tempo = score.Tempo;
        int index = firstBar;
        while (index <= lastBar)
        {
            int runStart = index;
            int runEnd = index;
            while (index <= lastBar)
            {
                var masterBar = score.MasterBars[index];
                bool tempoChanged = TempoChanges(masterBar, ref tempo);
                if (BreaksRun(masterBar, runStart, firstBar, tempoChanged) || !IsRestOnlyInEveryTrack(tracks, masterBar))
                {
                    break;
                }

                index++;
                if (masterBar.Index > runStart)
                {
                    runEnd = (int)masterBar.Index;
                }

                if (masterBar.IsRepeatEnd)
                {
                    break;
                }
            }

            if (runEnd > runStart)
            {
                runs.Add((runStart, runEnd));
            }
            else
            {
                // alphaTab moves on one bar even when the bars before it passed (so the bar after a single empty bar never starts a run).
                index++;
            }
        }

        return runs;
    }

    /// <summary>The run of two or more bars the bar is in, or null when the bar is drawn on its own.</summary>
    public static (int First, int Last)? RunAt(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar, int bar)
    {
        foreach (var run in Runs(score, tracks, firstBar, lastBar))
        {
            if (bar >= run.First && bar <= run.Last)
            {
                return run;
            }
        }

        return null;
    }

    private static bool TempoChanges(MasterBar masterBar, ref double tempo)
    {
        bool changed = false;
        foreach (var automation in masterBar.TempoAutomations)
        {
            if (automation.Value != tempo)
            {
                changed = true;
            }

            tempo = automation.Value;
        }

        return changed;
    }

    private static bool BreaksRun(MasterBar masterBar, int runStart, int firstBar, bool tempoChanged)
    {
        if (masterBar.AlternateEndings != 0 || masterBar.IsFreeTime || masterBar.IsAnacrusis || masterBar.Section != null)
        {
            return true;
        }

        if ((masterBar.IsRepeatStart && masterBar.Index != runStart) || (masterBar.Index != runStart && tempoChanged))
        {
            return true;
        }

        if ((masterBar.Fermata != null && masterBar.Fermata.Size > 0) || (masterBar.Directions != null && masterBar.Directions.Size > 0))
        {
            return true;
        }

        return runStart > firstBar && masterBar.PreviousMasterBar is { } previous && (masterBar.TimeSignatureCommon != previous.TimeSignatureCommon
            || masterBar.TimeSignatureNumerator != previous.TimeSignatureNumerator || masterBar.TimeSignatureDenominator != previous.TimeSignatureDenominator
            || masterBar.TripletFeel != previous.TripletFeel);
    }

    private static bool IsRestOnlyInEveryTrack(IReadOnlyList<Track> tracks, MasterBar masterBar)
    {
        foreach (var staff in tracks.SelectMany(track => track.Staves))
        {
            var bar = staff.Bars[(int)masterBar.Index];
            if (!bar.IsRestOnly)
            {
                return false;
            }

            if (bar.Index > 0 && (bar.KeySignature != bar.PreviousBar!.KeySignature || bar.KeySignatureType != bar.PreviousBar.KeySignatureType))
            {
                return false;
            }
        }

        return true;
    }
}
