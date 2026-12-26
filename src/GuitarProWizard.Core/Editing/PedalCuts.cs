using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A sustain pedal is marks in different bars: down in one, up in a later one. Where bars are taken out, this gives the bars on both sides of the cut the
/// marks that keep the pedal as each of them had it. One rule for Delete bars and for the parts of a run.
/// </summary>
internal static class PedalCuts
{
    private const double BarStart = 0;
    private const double BarEnd = 1;

    /// <summary>For each bar of the staff whether the pedal is down when it starts; one entry more for "no bar there", which counts as up.</summary>
    public static bool[] DownAtBarStarts(Staff staff)
    {
        var isDown = new bool[staff.Bars.Count + 1];
        bool now = false;
        for (int index = 0; index < staff.Bars.Count; index++)
        {
            isDown[index] = now;
            var last = staff.Bars[index].SustainPedals.OrderBy(mark => mark.RatioPosition).LastOrDefault();
            now = last is null ? now : last.PedalType != SustainPedalMarkerType.Up;
        }

        return isDown;
    }

    /// <summary>For each bar of the staff whether the pedal is lifted somewhere in it.</summary>
    public static bool[] LiftsInBars(Staff staff) =>
        [.. staff.Bars.Select(bar => bar.SustainPedals.Any(mark => mark.PedalType == SustainPedalMarkerType.Up))];

    /// <summary>
    /// Gives the bars next to a cut their marks. <paramref name="before"/> and <paramref name="after"/> are the bars that now stand side by side (null: none).
    /// <paramref name="wasDownBefore"/> says whether the pedal was down where the cut begins, <paramref name="isDownAfter"/> where it ends, and
    /// <paramref name="wasLifted"/> whether it was lifted in between, so two pedals do not melt into one.
    /// </summary>
    public static void Mend(Bar? before, Bar? after, bool wasDownBefore, bool isDownAfter, bool wasLifted)
    {
        bool downBefore = before is not null && wasDownBefore;
        bool downAfter = after is not null && isDownAfter && !after.SustainPedals.Any(IsLiftAtStart);
        if (before is not null && downBefore && (!downAfter || wasLifted))
        {
            LiftAtEnd(before);
        }

        if (after is not null && downAfter && (!downBefore || wasLifted))
        {
            PressAtStart(after);
        }
    }

    private static bool IsLiftAtStart(SustainPedalMarker mark) => mark.RatioPosition <= BarStart && mark.PedalType == SustainPedalMarkerType.Up;

    // alphaTab's finishing drops the second of two marks at one place, so a mark that stands there goes first.
    private static void LiftAtEnd(Bar bar)
    {
        Remove(bar, mark => mark.RatioPosition >= BarEnd);
        bar.SustainPedals.Add(new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Up, RatioPosition = BarEnd });
    }

    private static void PressAtStart(Bar bar)
    {
        Remove(bar, mark => mark.RatioPosition <= BarStart);
        bar.SustainPedals.Insert(0, new SustainPedalMarker { Bar = bar, PedalType = SustainPedalMarkerType.Down, RatioPosition = BarStart });
    }

    private static void Remove(Bar bar, Func<SustainPedalMarker, bool> isGone)
    {
        foreach (var mark in bar.SustainPedals.Where(isGone).ToList())
        {
            bar.SustainPedals.Remove(mark);
        }
    }
}
