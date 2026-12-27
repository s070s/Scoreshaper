using AlphaTab.Model;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// The sustain pedal for both merges of tracks. A pedal mark hangs on the bar of a staff, not on a voice, and a staff has one pedal: when the staff that keeps
/// the voices has no mark at all, it gets the marks of the first joined staff that has some. Every other pedal is left out and its track is named.
/// </summary>
internal static class MovedPedals
{
    private const double SamePlace = 0.000001;

    /// <returns>The marks that were added (for an undo) and one sentence for every track whose pedal was left out.</returns>
    public static (List<(Bar Bar, SustainPedalMarker Mark)> Added, List<string> Sentences) Copy(Staff target, IReadOnlyList<Staff> joined)
    {
        var added = new List<(Bar Bar, SustainPedalMarker Mark)>();
        var source = HasPedal(target) ? null : joined.FirstOrDefault(HasPedal);
        foreach (var bar in source?.Bars ?? [])
        {
            var to = target.Bars[(int)bar.Index];
            foreach (var pedal in bar.SustainPedals.Where(pedal => !Holds(to, pedal)))
            {
                var mark = new SustainPedalMarker { Bar = to, PedalType = pedal.PedalType, RatioPosition = pedal.RatioPosition };
                to.SustainPedals.Add(mark);
                added.Add((to, mark));
            }
        }

        // A mark that stands at the same place already is not lost.
        var sentences = joined.Where(staff => staff.Bars.Any(bar => bar.SustainPedals.Any(pedal => !Holds(target.Bars[(int)bar.Index], pedal))))
            .Select(staff => staff.Track.Name).Distinct()
            .Select(name => $"The sustain pedal of {name} was left out, because a staff has only one pedal.").ToList();
        return (added, sentences);
    }

    private static bool HasPedal(Staff staff) => staff.Bars.Any(bar => bar.SustainPedals.Count > 0);

    private static bool Holds(Bar bar, SustainPedalMarker pedal) =>
        bar.SustainPedals.Any(other => other.PedalType == pedal.PedalType && Math.Abs(other.RatioPosition - pedal.RatioPosition) < SamePlace);
}
