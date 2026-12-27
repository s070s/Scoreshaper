using GuitarProWizard.Core.Help;

namespace GuitarProWizard.Core.Editing;

/// <summary>Compare reads the files on the disk: when one of them is the open song with changes that are not saved, the list says so.</summary>
public static class UnsavedCompare
{
    public const string Sentence = "The open song was compared as it was last saved; your unsaved changes are not in this list.";

    /// <summary>The lines of the Compare window, with the sentence on top when it is true. <paramref name="openPath"/> is "" without an open file.</summary>
    public static IReadOnlyList<HelpBlock> WithNotice(IReadOnlyList<HelpBlock> lines, string firstPath, string secondPath, string openPath, bool hasUnsavedChanges)
    {
        bool isOpenSongCompared = IsSameFile(firstPath, openPath) || IsSameFile(secondPath, openPath);
        if (!hasUnsavedChanges || !isOpenSongCompared)
        {
            return lines;
        }

        return [new HelpBlock(HelpBlockKind.Paragraph, Sentence), .. lines];
    }

    private static bool IsSameFile(string path, string openPath) => string.Equals(path, openPath, StringComparison.OrdinalIgnoreCase);
}
