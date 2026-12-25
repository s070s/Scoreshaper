using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The repeat signs when bars are cut out of a song or put before it: no repeat may be left in half. Which start an end belongs to is the player's rule
/// (<see cref="RepeatPlayOrder"/>), so repeats inside repeats are right.
/// </summary>
internal static class RepeatSignCut
{
    private const string StartLeft = "A repeat start would be left without its end: delete the whole repeat.";
    private const string EndLeft = "A repeat end would be left without its start: delete the whole repeat.";

    /// <summary>
    /// For deleting the bars <paramref name="first"/> to <paramref name="last"/>: the refusal sentence or "", and the bar that gets the start sign of a
    /// deleted bar whose repeat goes on behind the deleted ones.
    /// </summary>
    public static (string Problem, MasterBar? NewStart) Plan(Score score, int first, int last)
    {
        MasterBar? newStart = null;
        var repeats = RepeatPlayOrder.StartSignOfEachEnd(BarInfoReader.Read(score)).GroupBy(pair => pair.Value, pair => pair.Key);
        foreach (var ends in repeats)
        {
            bool startGoes = ends.Key >= first && ends.Key <= last;
            bool keepsAnEnd = ends.Any(end => end < first || end > last);
            if (!startGoes && !keepsAnEnd)
            {
                return (StartLeft, null);
            }

            if (!startGoes || !keepsAnEnd)
            {
                continue;
            }

            // One bar holds one start sign, so a second repeat cannot begin there.
            var next = score.MasterBars[last + 1];
            if (next.IsRepeatStart || newStart is not null)
            {
                return (EndLeft, null);
            }

            newStart = next;
        }

        return ("", newStart);
    }

    /// <summary>
    /// For bars put before the first bar: when the first repeat end has no start sign, the repeat begins with the old first bar, which gets the sign so the
    /// new bars are not repeated. Returns that bar; null when nothing is to do.
    /// </summary>
    public static MasterBar? StartForFirstEnd(Score score)
    {
        var firstSign = score.MasterBars.FirstOrDefault(masterBar => masterBar.IsRepeatStart || masterBar.IsRepeatEnd);
        if (firstSign is null || firstSign.IsRepeatStart)
        {
            return null;
        }

        var oldFirst = score.MasterBars[0];
        oldFirst.IsRepeatStart = true;
        return oldFirst;
    }

    /// <summary>
    /// For a copy whose bars outside <paramref name="first"/> to <paramref name="last"/> are cut off next: an end whose repeat begins before the first
    /// kept bar goes, a start sign whose ends are all behind the last kept bar goes, and a repeat without a sign keeps its beginning when bars before it
    /// are cut off.
    /// </summary>
    public static void MendKept(Score copy, int first, int last)
    {
        var bars = BarInfoReader.Read(copy);
        var signed = RepeatPlayOrder.StartSignOfEachEnd(bars).GroupBy(pair => pair.Value, pair => pair.Key);
        foreach (var ends in signed.Where(ends => ends.Key >= first && ends.Key <= last && ends.All(end => end > last)))
        {
            // The end of a repeat inside it may stay, so this start sign is not the lonely one that has no end at all behind it.
            copy.MasterBars[ends.Key].IsRepeatStart = false;
        }

        var starts = RepeatBlockFinder.FindStartOfEachEnd(bars);
        foreach (var (end, start) in starts.Where(pair => pair.Key >= first && pair.Key <= last))
        {
            if (start < first)
            {
                copy.MasterBars[end].RepeatCount = 0;
            }
            else if (first > 0 && start > first)
            {
                copy.MasterBars[start].IsRepeatStart = true;
            }
        }
    }
}
