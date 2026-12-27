using System.Net;

namespace GuitarProWizard.Core.Help;

/// <summary>Where in the user guide a help request opens: the address of the guide file, with the chapter when there is one.</summary>
public static class GuideLink
{
    /// <summary>The id of the Editor chapter in the guide (the heading "Editor").</summary>
    public const string EditorChapter = "editor";

    /// <summary>The id of the Audio input chapter in the guide (the heading "Audio input").</summary>
    public const string AudioChapter = "audio-input";

    /// <summary>The id of the Piano roll chapter in the guide (the heading "Piano roll"); F1 opens it while the roll has the keyboard.</summary>
    public const string PianoRollChapter = "piano-roll";

    /// <summary>The id of the Settings reference chapter in the guide; F1 opens it while the All settings page is shown.</summary>
    public const string SettingsChapter = "settings-reference";

    /// <summary>The chapter F1 opens for what is on show; "" is the top of the guide. All settings lies over every area, so it comes first.</summary>
    public static string ChapterFor(bool isSettingsOpen, bool isEditor, bool isAudio, bool rollHasKeyboard)
    {
        if (isSettingsOpen)
        {
            return SettingsChapter;
        }

        if (isEditor)
        {
            return rollHasKeyboard ? PianoRollChapter : EditorChapter;
        }

        return isAudio ? AudioChapter : "";
    }

    /// <summary>The guide file itself for no chapter, otherwise a file address that ends in "#chapter", so the browser scrolls to it.</summary>
    public static string Address(string guidePath, string chapter)
    {
        if (chapter.Length == 0)
        {
            return guidePath;
        }

        return new Uri(guidePath).AbsoluteUri + "#" + chapter;
    }

    /// <summary>Windows drops the "#chapter" of a file address it is asked to open, so a chapter is reached through a small page that sends the browser there.</summary>
    public static bool NeedsRedirectPage(string chapter) => chapter.Length > 0;

    /// <summary>The small page that sends the browser on to the guide at the chapter (the escaped file address, "#chapter" included).</summary>
    public static string RedirectPage(string guidePath, string chapter)
    {
        string target = WebUtility.HtmlEncode(Address(guidePath, chapter));
        return "<!DOCTYPE html>\r\n" +
               "<html><head><meta charset=\"utf-8\">\r\n" +
               $"<meta http-equiv=\"refresh\" content=\"0; url={target}\">\r\n" +
               "<title>ScoreShaper guide</title></head>\r\n" +
               $"<body><p><a href=\"{target}\">Open the ScoreShaper guide</a></p></body></html>\r\n";
    }
}
