namespace GuitarProWizard.Core.Editing;

/// <summary>What the lines above the music keep and lose when the window goes on with something else.</summary>
public static class StatusLines
{
    public const string LastTrackStays = "At least one track stays on screen.";

    /// <summary>
    /// Whether a start of the music writes the message line: a problem always shows. With nothing to say the line is emptied, except after
    /// another action whose sentence is to stay (<paramref name="keepsMessage"/>).
    /// </summary>
    public static bool PlayWrites(string problem, bool keepsMessage) => !keepsMessage || problem.Length > 0;

    /// <summary>The line with the notice behind the sentence that stands there; a notice that is empty or already there changes nothing.</summary>
    public static string WithNotice(string standing, string notice)
    {
        if (notice.Length == 0 || standing.Contains(notice, StringComparison.Ordinal))
        {
            return standing;
        }

        return standing.Length == 0 ? notice : $"{standing} {notice}";
    }

    /// <summary>
    /// What is left of the save notice at the first change of the song. A passing notice (saved, or for information) goes. A warning stays,
    /// without the <paramref name="savedSentence"/> of the save in front of it, which is no longer true.
    /// </summary>
    public static string SaveNoticeAfterChange(string notice, string savedSentence, bool isPassing)
    {
        if (isPassing)
        {
            return "";
        }

        bool startsWithSaved = savedSentence.Length > 0 && notice.StartsWith(savedSentence, StringComparison.Ordinal);
        return startsWithSaved ? notice[savedSentence.Length..].TrimStart() : notice;
    }
}
