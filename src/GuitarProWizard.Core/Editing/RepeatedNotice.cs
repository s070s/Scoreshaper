namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A screen reader is told about the line above the music when its text changes. A refusal that comes again changes nothing, so it is counted,
/// and the count is what has the line spoken once more; the line on the screen stays as it is.
/// </summary>
public static class RepeatedNotice
{
    /// <summary>The count after <paramref name="written"/> goes into the line that shows <paramref name="shown"/>: one more for a refusal that is there already.</summary>
    public static int CountAfter(int count, string shown, string written, bool isRefusal) =>
        isRefusal && written.Length > 0 && written == shown ? count + 1 : count;
}
