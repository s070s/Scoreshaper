using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which bars a selection names, for the tools that work on bars.</summary>
public static class BarChoice
{
    /// <summary>The bars the selection touches, each track, staff and bar once, in song order; null when one of them is no longer in the song.</summary>
    public static List<Bar>? Find(Score score, IReadOnlyList<SelectedItem> items)
    {
        var bars = new List<Bar>();
        var places = items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Bar)).Distinct().Order();
        foreach (var (track, staff, bar) in places)
        {
            if (track >= score.Tracks.Count || staff >= score.Tracks[track].Staves.Count || bar >= score.Tracks[track].Staves[staff].Bars.Count)
            {
                return null;
            }

            bars.Add(score.Tracks[track].Staves[staff].Bars[bar]);
        }

        return bars;
    }

    /// <summary>
    /// "" when the selected bars follow each other, else the sentence that names the bars in between: a tool that works from the first to the last selected
    /// bar would change them too. With <paramref name="staves"/> (a tool for those staves only) a bar in between without a note on them does not count, as a box
    /// or a filter takes notes only.
    /// </summary>
    public static string GapProblem(IReadOnlyList<SelectedItem> items, IReadOnlyCollection<Staff>? staves = null)
    {
        var chosen = items.Select(item => item.Position.Bar).ToHashSet();
        if (chosen.Count == 0)
        {
            return "";
        }

        var missed = Enumerable.Range(chosen.Min(), chosen.Max() - chosen.Min() + 1)
            .Where(bar => !chosen.Contains(bar) && (staves is null || staves.Any(staff => HasNotes(staff, bar))))
            .Select(bar => (bar + 1).ToString(CultureInfo.InvariantCulture))
            .ToList();
        if (missed.Count == 0)
        {
            return "";
        }

        string names = missed.Count == 1 ? $"Bar {missed[0]} lies" : $"Bars {string.Join(", ", missed.SkipLast(1))} and {missed[^1]} lie";
        string verb = missed.Count == 1 ? "is" : "are";
        return $"{names} between the selected bars but {verb} not selected. Select bars in a row first.";
    }

    private static bool HasNotes(Staff staff, int bar) => bar < staff.Bars.Count && staff.Bars[bar].Voices.SelectMany(voice => voice.Beats).Any(beat => beat.Notes.Count > 0);
}
