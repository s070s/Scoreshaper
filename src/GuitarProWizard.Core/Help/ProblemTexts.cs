namespace GuitarProWizard.Core.Help;

/// <summary>What the boxes about an unexpected problem say of the person's songs: only what the program knows for sure.</summary>
public static class ProblemTexts
{
    public const string FilesUnchanged = "Your song files were not changed.";

    private const string LookAtTheSong = " Look at the song in the Editor before you save it: your last step may be done or not.";

    /// <summary>For a box that comes while the app runs. With a song open in the Editor its last step may be half done, so they are told to look.</summary>
    public static string WhileRunning(bool isSongOpen)
    {
        string text = "Your song files were not changed, and the app is still open.";
        return isSongOpen ? text + LookAtTheSong : text;
    }
}
