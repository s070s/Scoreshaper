namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Which groups of the files panel are open while a search is typed and after it: a search shows what it found, and an empty box gives every
/// group back the state the user left it in, also a group that the search took away for a while.
/// </summary>
public sealed class SearchGroups
{
    private readonly HashSet<string> closed = new(StringComparer.Ordinal);
    private string builtText = "";

    /// <summary>Before the tree is built again: notes a shown group's state, unless the tree was built for a search.</summary>
    public void Note(string name, bool isOpen)
    {
        if (builtText.Length > 0)
        {
            return;
        }

        if (isOpen)
        {
            closed.Remove(name);
        }
        else
        {
            closed.Add(name);
        }
    }

    /// <summary>
    /// Whether the group is open in the tree built for <paramref name="searchText"/>. A new text opens every group; the same text leaves a group
    /// as it is now, so one closed by hand during a search stays closed.
    /// </summary>
    public bool IsOpen(string searchText, string name, bool isOpenNow)
    {
        if (searchText.Length == 0)
        {
            return !closed.Contains(name);
        }

        return searchText != builtText || isOpenNow;
    }

    public void Built(string searchText) => builtText = searchText;
}
