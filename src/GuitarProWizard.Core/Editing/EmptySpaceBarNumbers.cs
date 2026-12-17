using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A bar with empty space (<see cref="BarRules.HasEmptySpace"/>) shows its bar number in red, like an unfinished bar in Guitar Pro. alphaTab draws an empty beat as
/// nothing, so the red number is the only sign. The colour is a bar style set for one drawing; the caller puts every style back, so the song never keeps it.
/// </summary>
public static class EmptySpaceBarNumbers
{
    private static readonly Color Red = new(220, 40, 40, 255);

    // The bar number sits on the top staff shown, whichever kind it is.
    private static readonly BarSubElement[] NumberParts =
    [
        BarSubElement.StandardNotationBarNumber,
        BarSubElement.GuitarTabsBarNumber,
        BarSubElement.SlashBarNumber,
        BarSubElement.NumberedBarNumber,
    ];

    /// <summary>Colours the bar number of every bar with empty space; returns what to give back to <see cref="Restore"/>.</summary>
    public static List<(Bar Bar, BarStyle? Style)> Show(IEnumerable<Bar> bars)
    {
        var painted = new List<(Bar Bar, BarStyle? Style)>();
        foreach (var bar in bars.Where(BarRules.HasEmptySpace))
        {
            painted.Add((bar, bar.Style));
            var style = new BarStyle();
            NumberParts.ToList().ForEach(part => style.Colors.Set(part, Red));
            bar.Style = style;
        }

        return painted;
    }

    /// <summary>Gives every bar the style it had before <see cref="Show"/>.</summary>
    public static void Restore(List<(Bar Bar, BarStyle? Style)> painted) => painted.ForEach(item => item.Bar.Style = item.Style);
}
