namespace GuitarProWizard.Core.Help;

/// <summary>Where in the user guide a help request opens: the address of the guide file, with the chapter when there is one.</summary>
public static class GuideLink
{
    /// <summary>The id of the Editor chapter in the guide (the heading "Editor").</summary>
    public const string EditorChapter = "editor";

    /// <summary>The guide file itself for no chapter, otherwise a file address that ends in "#chapter", so the browser scrolls to it.</summary>
    public static string Address(string guidePath, string chapter)
    {
        if (chapter.Length == 0)
        {
            return guidePath;
        }

        return new Uri(guidePath).AbsoluteUri + "#" + chapter;
    }
}
