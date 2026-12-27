namespace GuitarProWizard.Core.Help;

/// <summary>What a press of the left button on a row does to the choice.</summary>
public enum RowPress
{
    /// <summary>The table chooses as it always does.</summary>
    PassOn,

    /// <summary>Held back so a drag takes every chosen row; a click without a drag then chooses the row alone.</summary>
    ChooseAloneAtRelease,

    /// <summary>Held back so a drag takes every chosen row; a click without a drag then takes the row out of the choice.</summary>
    TakeOutAtRelease,
}

/// <summary>What the mouse does to the rows of the results table: which click opens a row, and what a press does to the choice.</summary>
public static class ResultsClick
{
    private const int DoubleClick = 2;

    /// <summary>
    /// A double-click on a part row. A click on a row's own button (arrow, play) or on the scroll bar keeps its meaning, and a song row has nothing new:
    /// its arrow opens and closes it.
    /// </summary>
    public static bool Opens(int clickCount, bool isOnOwnControl, bool isSongRow) => clickCount == DoubleClick && !isOnOwnControl && !isSongRow;

    /// <summary>A press on a chosen row must not change the choice yet, or a drag would not take what was chosen. Shift stays the table's own.</summary>
    public static RowPress PressOf(bool isChosen, int chosenCount, bool isControlDown, bool isShiftDown)
    {
        if (!isChosen || isShiftDown)
        {
            return RowPress.PassOn;
        }

        if (isControlDown)
        {
            return RowPress.TakeOutAtRelease;
        }

        return chosenCount > 1 ? RowPress.ChooseAloneAtRelease : RowPress.PassOn;
    }

    /// <summary>The order the chosen rows are put back in so that the clicked row leads: the menu's commands work on the first one.</summary>
    public static List<T> ClickedFirst<T>(T clicked, IEnumerable<T> chosen) where T : class => [clicked, .. chosen.Where(row => row != clicked)];
}
