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
    /// <summary>The most draws of one drawing (<see cref="DrawApart"/>): every failed draw costs time, so later tries open many joined rests at once.</summary>
    private const int MostDraws = 6;

    /// <summary>After this failed draw the rests that are likely to fail are opened together with the failing one.</summary>
    private const int FailureThatOpensLikelyRests = 2;

    /// <summary>After this failed draw every rest from the failing line on is opened. A draw with no bar set apart is then the only one left.</summary>
    private const int FailureThatOpensAllLaterRests = MostDraws - 2;

    /// <summary>How far before a joined rest its line's marks are looked for.</summary>
    private const int BarsLookedBackForMarks = 4;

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

    /// <summary>
    /// Runs <paramref name="draw"/>, which draws the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> with the bars of <see cref="SetApart"/> apart.
    /// alphaTab fails to lay out a joined rest that follows two or more marks above the same line (a tempo and a swing sign, palm mute and let ring, marks on two bars).
    /// Which bars share a line is known only while it draws, so a drawing that fails is made again with the next joined rest of the failing line drawn bar by bar
    /// (those bars are added to <paramref name="apart"/>). The second failure also opens the later rests that have marks before them, the fourth every later rest,
    /// and the last draw sets no bar apart: at most <see cref="MostDraws"/> draws. The draw starts from nothing each time it is called.
    /// </summary>
    /// <param name="joinsRests">False when the drawing joins no rests: a failure is then not one this can repair.</param>
    /// <param name="failedLineStart">After a failed draw: the first bar of the line alphaTab was laying out (the bar after the last drawn line).</param>
    public static void DrawApart(Score score, IReadOnlyList<Track> tracks, List<MasterBar> apart, int firstBar, int lastBar, bool joinsRests,
        Func<int> failedLineStart, Action draw)
    {
        int failures = 0;
        while (true)
        {
            try
            {
                draw();
                return;
            }
            catch (InvalidDataException)
            {
                failures++;
                int lineStart = Math.Max(firstBar, failedLineStart());
                bool canOpen = joinsRests && failures <= FailureThatOpensAllLaterRests;
                if (canOpen && OpenRuns(score, tracks, apart, firstBar, lastBar, lineStart, failures))
                {
                    continue;
                }

                if (apart.Count == 0)
                {
                    throw;
                }

                break;
            }
        }

        Rejoin(apart);
        apart.Clear();
        draw();
    }

    /// <summary>
    /// Sets bars of joined rests after the line's first bar apart (a rest that starts a line never fails): the first one, which failed, and on some failures more
    /// (see <see cref="DrawApart"/>). False when there is none.
    /// </summary>
    private static bool OpenRuns(Score score, IReadOnlyList<Track> tracks, List<MasterBar> apart, int firstBar, int lastBar, int lineStart, int failures)
    {
        var runs = Runs(score, tracks, firstBar, lastBar);
        int failing = runs.FindIndex(run => run.First > lineStart);
        if (failing < 0)
        {
            return false;
        }

        var toOpen = new List<(int First, int Last)> { runs[failing] };
        for (int index = failing + 1; index < runs.Count; index++)
        {
            int earliest = Math.Max(runs[index - 1].Last + 1, runs[index].First - BarsLookedBackForMarks);
            bool opensToo = failures == FailureThatOpensAllLaterRests
                || (failures == FailureThatOpensLikelyRests && HasTwoMarksAbove(score, tracks, earliest, runs[index].First - 1));
            if (opensToo)
            {
                toOpen.Add(runs[index]);
            }
        }

        var bars = toOpen.SelectMany(run => score.MasterBars.Skip(run.First).Take(run.Last - run.First + 1)).Where(masterBar => !masterBar.IsAnacrusis).ToList();
        bars.ForEach(masterBar => masterBar.IsAnacrusis = true);
        apart.AddRange(bars);
        return true;
    }

    /// <summary>Two or more marks above the line in these bars: on a line with a joined rest after them alphaTab's layout is likely to fail.</summary>
    private static bool HasTwoMarksAbove(Score score, IReadOnlyList<Track> tracks, int firstBar, int lastBar)
    {
        int marks = 0;
        for (int index = firstBar; index <= lastBar; index++)
        {
            marks += MarksAbove(score.MasterBars[index], BeatsOf(tracks, index).ToList());
        }

        return marks >= 2;
    }

    /// <summary>The number of kinds of marks alphaTab writes above the line for this bar.</summary>
    private static int MarksAbove(MasterBar masterBar, List<Beat> beats)
    {
        var previousFeel = masterBar.PreviousMasterBar?.TripletFeel ?? TripletFeel.NoTripletFeel;
        bool[] marks =
        [
            masterBar.Section != null,
            masterBar.TempoAutomations.Any(mark => mark.IsVisible),
            masterBar.TripletFeel != previousFeel,
            masterBar.AlternateEndings != 0,
            masterBar.Fermata is { Size: > 0 } || beats.Any(beat => beat.Fermata != null),
            beats.Any(beat => !string.IsNullOrEmpty(beat.Text)),
            beats.Any(beat => beat.HasChord),
            beats.Any(beat => beat.Crescendo != CrescendoType.None),
            beats.Any(beat => beat.Ottava != Ottavia.Regular),
            beats.Any(beat => beat.Notes.Any(note => note.Vibrato != VibratoType.None)),
            beats.Any(beat => beat.Notes.Any(note => note.IsLetRing)),
            beats.Any(beat => beat.Notes.Any(note => note.IsPalmMute)),
        ];
        return marks.Count(isThere => isThere);
    }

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
            bool showsSomething = tempoChanged || ShowsItsOwnMarks(masterBar, isFirstDrawn: index == firstBar) || HasWritingOnARest(tracks, index)
                || EndsACountedRepeat(masterBar);
            if (index >= firstBar && showsSomething && !HasHairpin(tracks, index))
            {
                alone.Add(index);
            }
        }

        return alone;
    }

    /// <summary>
    /// A repeat end that says how often it plays ("x3"; a repeat that plays twice has no text). alphaTab reads that number from the first bar of a joined rest,
    /// which would print "x0".
    /// </summary>
    private static bool EndsACountedRepeat(MasterBar masterBar) => masterBar.IsRepeatEnd && masterBar.RepeatCount > 2;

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
            // A bar that repeats notes by a sign holds none of its own, but its player plays.
            if (!bar.IsRestOnly || SimileRests.RepeatsMusic(bar))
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
