using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Go to bar (VIE-007, Ctrl+G): the box takes a bar number (the one-line view) or a page number (the page view) and
/// moves the cursor to the start of that bar or page. A page is as many bars as the music area shows now, so page 2
/// starts at the bar after the bars of page 1. The window then scrolls to the cursor (<see cref="EditorScreen.ShowCursor"/>).
/// </summary>
public static class EditorGoTo
{
    /// <summary>"Page number" in the page view, else "Bar number" (the box's label).</summary>
    public static string Prompt(EditorLayout layout) => layout == EditorLayout.Page ? "Page number" : "Bar number";

    /// <summary>The bars the music area shows in the last drawing (at least 1).</summary>
    public static int BarsPerPage(EditorScreen screen)
    {
        var placed = screen.Placed;
        return placed.Count == 0 ? 1 : Math.Max(1, placed[^1].Line.LastBar - placed[0].Line.FirstBar + 1);
    }

    /// <summary>Moves the cursor as the text says (its selection ends); an unusable text or a number out of range is refused with a plain sentence and nothing moves.</summary>
    public static EditResult Run(EditorScreen screen, string text)
    {
        bool isPage = screen.Layout == EditorLayout.Page;
        int barCount = screen.Score.MasterBars.Count;
        int step = isPage ? BarsPerPage(screen) : 1;
        int last = isPage ? (barCount + step - 1) / step : barCount;
        string word = isPage ? "page" : "bar";
        string sentence = last == 1 ? $"This song has only one {word}: write 1." : $"Write a {word} number from 1 to {last}.";
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > last)
        {
            return EditResult.Refused(sentence);
        }

        screen.Selection.Clear();
        screen.Cursor.GoToBar((number - 1) * step);
        return EditResult.Done([]);
    }
}
