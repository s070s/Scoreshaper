namespace GuitarProWizard.Core.Help;

/// <summary>Which click on the results table opens the row in the Editor, as Enter does.</summary>
public static class ResultsClick
{
    private const int DoubleClick = 2;

    /// <summary>
    /// A double-click on a part row. A click on a row's own button (arrow, play) or on the scroll bar keeps its meaning, and a song row has nothing new:
    /// its arrow opens and closes it.
    /// </summary>
    public static bool Opens(int clickCount, bool isOnOwnControl, bool isSongRow) => clickCount == DoubleClick && !isOnOwnControl && !isSongRow;
}
