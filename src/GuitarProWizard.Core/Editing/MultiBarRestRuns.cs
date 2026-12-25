using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Which bars alphaTab draws as one multi-bar rest (View menu, Multi-bar rests): two or more bars in a row that hold only rests in every shown track. A run breaks at a
/// bar with a marker (section name), a time signature, key signature or tempo change, a repeat, an ending, a fermata, a jump sign, a free-time bar or a pickup bar.
/// alphaTab keeps this rule inside itself, so it is repeated here (the same steps, the same order) to know which bars a drawn multi-bar rest covers and which run the
/// cursor is in. alphaTab draws nothing above a joined rest and misses some changes, so a drawing sets the bars that show something of their own apart
/// (<see cref="SetApart"/>); the same list of reasons breaks the runs here.
/// </summary>
public static class MultiBarRestRuns
{
    /// <summary>Every run of two or more bars drawn as one multi-bar rest when the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> are drawn, by the first and last bar of the run.</summary>
    public static List<(int First, int Last)> Runs(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar)
    {
        var runs = new List<(int First, int Last)>();
        var alone = BarsShownAlone(score, tracks, firstBar, lastBar);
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
                if (alone.Contains(index) || BreaksRun(masterBar, runStart, tempoChanged) || !IsRestOnlyInEveryTrack(tracks, masterBar))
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

    /// <summary>
    /// Sets the rest bars that show something of their own as pickup bars, for the drawing only: alphaTab ends a multi-bar rest at a pickup bar, draws that bar on its
    /// own and reads the flag nowhere else while drawing. Returns the bars for <see cref="Rejoin"/>.
    /// </summary>
    public static List<MasterBar> SetApart(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar)
    {
        var apart = BarsShownAlone(score, tracks, firstBar, lastBar).Select(bar => score.MasterBars[bar])
            .Where(masterBar => !masterBar.IsAnacrusis && IsRestOnlyInEveryTrack(tracks, masterBar)).ToList();
        apart.ForEach(masterBar => masterBar.IsAnacrusis = true);
        return apart;
    }

    /// <summary>Takes the pickup flags of <see cref="SetApart"/> off again.</summary>
    public static void Rejoin(List<MasterBar> apart) => apart.ForEach(masterBar => masterBar.IsAnacrusis = false);

    /// <summary>The bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> that show something a joined rest would lose.</summary>
    private static HashSet<int> BarsShownAlone(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar)
    {
        var alone = new HashSet<int>();
        double tempo = score.Tempo;
        for (int index = 0; index <= lastBar; index++)
        {
            var masterBar = score.MasterBars[index];
            // The tempo is followed from the first bar of the song, so a mark that only repeats it cuts no rest.
            bool tempoChanged = TempoChanges(masterBar, ref tempo);
            bool showsSomething = tempoChanged || ShowsItsOwnMarks(masterBar, isFirstDrawn: index == firstBar) || HasWritingOnARest(tracks, index);
            if (index >= firstBar && showsSomething && !HasHairpin(tracks, index))
            {
                alone.Add(index);
            }
        }

        return alone;
    }

    /// <summary>A new time signature or swing, a tempo mark with words; on the first drawn bar also any tempo mark or swing sign.</summary>
    private static bool ShowsItsOwnMarks(MasterBar masterBar, bool isFirstDrawn)
    {
        if (masterBar.PreviousMasterBar is { } previous && (masterBar.TimeSignatureCommon != previous.TimeSignatureCommon
            || masterBar.TimeSignatureNumerator != previous.TimeSignatureNumerator || masterBar.TimeSignatureDenominator != previous.TimeSignatureDenominator
            || masterBar.TripletFeel != previous.TripletFeel))
        {
            return true;
        }

        if (masterBar.TempoAutomations.Any(mark => mark.IsVisible && (isFirstDrawn || !string.IsNullOrEmpty(mark.Text))))
        {
            return true;
        }

        return isFirstDrawn && masterBar.TripletFeel != TripletFeel.NoTripletFeel;
    }

    /// <summary>A text, chord name, lyrics or swell on a beat of the bar.</summary>
    private static bool HasWritingOnARest(IReadOnlyList<Track> tracks, int bar) => BeatsOf(tracks, bar)
        .Any(beat => !string.IsNullOrEmpty(beat.Text) || beat.HasChord || beat.Lyrics?.Any(line => !string.IsNullOrEmpty(line)) == true
            || beat.Fade != FadeType.None);

    /// <summary>alphaTab cannot lay out a hairpin on a rest bar drawn alone beside a joined rest (the drawing fails), so such a bar is left as it is.</summary>
    private static bool HasHairpin(IReadOnlyList<Track> tracks, int bar) =>
        BeatsOf(tracks, bar).Any(beat => beat.IsRest && beat.Crescendo != CrescendoType.None);

    private static IEnumerable<Beat> BeatsOf(IReadOnlyList<Track> tracks, int bar) =>
        tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars[bar].Voices).SelectMany(voice => voice.Beats);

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

    private static bool BreaksRun(MasterBar masterBar, int runStart, bool tempoChanged)
    {
        if (masterBar.AlternateEndings != 0 || masterBar.IsFreeTime || masterBar.IsAnacrusis || masterBar.Section != null)
        {
            return true;
        }

        if ((masterBar.IsRepeatStart && masterBar.Index != runStart) || (masterBar.Index != runStart && tempoChanged))
        {
            return true;
        }

        return (masterBar.Fermata != null && masterBar.Fermata.Size > 0) || (masterBar.Directions != null && masterBar.Directions.Size > 0);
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
