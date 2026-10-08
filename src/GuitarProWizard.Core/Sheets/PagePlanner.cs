namespace GuitarProWizard.Core.Sheets;

/// <summary>Where one piece goes on its page: its top (from the top of the music area) and its size factor.</summary>
public sealed record PiecePlacement(int Piece, double Top, double Scale);

/// <summary>
/// Puts lines of music on pages like an engraver: a line is never cut at the bottom of a page, a line taller than a
/// page is shrunk to fit, and full pages spread their lines evenly (the last page stays packed at the top).
/// </summary>
public static class PagePlanner
{
    /// <summary>A line that must be shrunk anyway stays on a page that still has this share of a page free.</summary>
    private const double SmallestShareForShrunkLine = 0.75;

    /// <param name="heights">Each piece's height on the page.</param>
    /// <param name="firstPageSpace">Height for music on page 1 (below the heading).</param>
    /// <param name="otherPageSpace">Height for music on the other pages.</param>
    /// <param name="mostExtraGap">The most space added between two lines when a full page is spread.</param>
    public static List<List<PiecePlacement>> Plan(IReadOnlyList<double> heights, double firstPageSpace, double otherPageSpace, double mostExtraGap)
    {
        var pages = new List<List<PiecePlacement>>();
        var page = new List<PiecePlacement>();
        double space = firstPageSpace;
        double used = 0;
        for (int piece = 0; piece < heights.Count; piece++)
        {
            double height = heights[piece];
            // Shrinking such a line a little more beats leaving most of this page empty (for example page 1 with
            // only the tuning above the music).
            bool shrinksHere = height > otherPageSpace && space - used >= otherPageSpace * SmallestShareForShrunkLine;
            if (page.Count > 0 && used + height > space && !shrinksHere)
            {
                pages.Add(Spread(page, space - used, mostExtraGap));
                page = [];
                space = otherPageSpace;
                used = 0;
            }

            // Only a line taller than a whole page is shrunk; it then fills the rest of the page.
            double scale = height > space - used ? (space - used) / height : 1;
            page.Add(new PiecePlacement(piece, used, scale));
            used += height * scale;
        }

        if (page.Count > 0)
        {
            pages.Add(page);
        }

        return pages;
    }

    /// <summary>A full page: the space left is shared between the lines, up to mostExtraGap per gap.</summary>
    private static List<PiecePlacement> Spread(List<PiecePlacement> page, double spaceLeft, double mostExtraGap)
    {
        if (page.Count < 2 || spaceLeft <= 0)
        {
            return page;
        }

        double extraPerGap = Math.Min(spaceLeft / (page.Count - 1), mostExtraGap);
        return page.Select((placement, index) => placement with { Top = placement.Top + index * extraPerGap }).ToList();
    }
}
