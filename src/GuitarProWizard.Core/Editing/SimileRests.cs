using System.Reflection;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A bar marked "repeat the previous bar" holds no notes of its own, so alphaTab takes it for a rest: it joins such bars into one multi-bar rest and hides the
/// staff of a line that holds only them. While a page is drawn, a marked bar that repeats notes therefore counts as music.
/// </summary>
public static class SimileRests
{
    // alphaTab decides both once, when the song is finished, and lets nobody else set them.
    private static readonly FieldInfo? BarIsEmpty = typeof(Bar).GetField("_isEmpty", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? BarIsRestOnly = typeof(Bar).GetField("_isRestOnly", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>False when alphaTab no longer has these fields; a drawing then joins no rests and hides no staves.</summary>
    public static bool CanCountAsMusic => BarIsEmpty != null && BarIsRestOnly != null;

    /// <summary>True for a marked bar whose played bar has notes.</summary>
    public static bool RepeatsMusic(Bar bar) => bar.SimileMark != SimileMark.None && !SimileWriter.PlayedBar(bar).IsRestOnly;

    /// <summary>Makes the marked bars that repeat notes count as bars with music; returns what puts them back after the drawing.</summary>
    public static Action CountAsMusic(IEnumerable<Bar> bars)
    {
        if (!CanCountAsMusic)
        {
            return () => { };
        }

        var marked = bars.Where(RepeatsMusic).Select(bar => (Bar: bar, bar.IsEmpty, bar.IsRestOnly)).ToList();
        marked.ForEach(entry => Set(entry.Bar, isEmpty: false, isRestOnly: false));
        return () => marked.ForEach(entry => Set(entry.Bar, entry.IsEmpty, entry.IsRestOnly));
    }

    private static void Set(Bar bar, bool isEmpty, bool isRestOnly)
    {
        BarIsEmpty!.SetValue(bar, isEmpty);
        BarIsRestOnly!.SetValue(bar, isRestOnly);
    }
}
