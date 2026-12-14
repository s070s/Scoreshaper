namespace GuitarProWizard.Core.Help;

/// <summary>The sentence shown when Windows cannot open a file or web page with its default program.</summary>
public static class OpenProblemText
{
    /// <summary>The Windows error "no application is associated with the specified file" (ERROR_NO_ASSOCIATION).</summary>
    public const int NoAssociationErrorCode = 1155;

    /// <summary>
    /// For a file type without a program: the file ending and what to do, without the full path or Windows' raw message.
    /// Any other problem keeps the target and says what to do; Windows' own message is not shown.
    /// </summary>
    public static string For(string target, int nativeErrorCode)
    {
        string fileEnding = Path.GetExtension(target);
        bool hasNoProgram = nativeErrorCode == NoAssociationErrorCode && fileEnding.Length > 1;
        if (hasNoProgram)
        {
            return $"Windows has no program for {fileEnding} files. Use Open in the Editor, or install a program that opens them.";
        }

        return $"Could not open {target}. Check that it is still there, then try again.";
    }
}
