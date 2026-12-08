using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Go to bar (VIE-007, Ctrl+G): the box takes a bar number, in the one-line view and in the page view alike, and
/// moves the cursor to the start of that bar. The window then scrolls to the cursor (<see cref="EditorScreen.ShowCursor"/>).
/// </summary>
public static class EditorGoTo
{
    /// <summary>The box's label.</summary>
    public const string Prompt = "Bar number";

    /// <summary>Moves the cursor as the text says (its selection ends); an unusable text or a number out of range is refused with a plain sentence and nothing moves.</summary>
    public static EditResult Run(EditorScreen screen, string text)
    {
        int barCount = screen.Score.MasterBars.Count;
        string sentence = barCount == 1 ? "This song has only one bar: write 1." : $"Write a bar number from 1 to {barCount}.";
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > barCount)
        {
            return EditResult.Refused(sentence);
        }

        screen.Selection.Clear();
        screen.Cursor.GoToBar(number - 1);
        return EditResult.Done([]);
    }
}
