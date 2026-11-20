using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>The Support page: where to write, what to send, and the support details to copy.</summary>
public static class SupportPage
{
    private const string Text =
        "Write to me through the store page where you got ScoreShaper. I reply within 1 week.\n\n" +
        "Please send:\n" +
        "- the support details below (press Copy support details),\n" +
        "- the log.txt and report.csv files of the run: open the newest folder inside _reports, which is inside your save folder (its name is the date and time),\n" +
        "- after a \"ScoreShaper hit a problem\" message: the newest file in the problem logs folder (press Open problem logs).\n";

    /// <summary>The two store links come after the first paragraph.</summary>
    private const int LinksAfterBlock = 1;

    public static void Show()
    {
        var extras = new PageExtras
        {
            Links = [new PageLink("Gumroad", () => Open(HelpTexts.GumroadPage)), new PageLink("itch.io", () => Open(HelpTexts.ItchPage))],
            LinksAfterBlock = LinksAfterBlock,
            DetailsHeading = "Your support details",
            Details = HelpTexts.SupportDetails(),
            ExtraButtonText = "Open problem logs",
            ExtraAction = OpenProblemLogs,
        };
        Dialogs.ShowText("Support", Text, extras);
    }

    private static void Open(string address)
    {
        string problem = HelpTexts.OpenWithWindows(address);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    private static void OpenProblemLogs()
    {
        string folder = CrashLog.Folder;
        bool hasLogs = System.IO.Directory.Exists(folder) && System.IO.Directory.EnumerateFileSystemEntries(folder).Any();
        if (!hasLogs)
        {
            Dialogs.ShowMessage("No problems have been logged.");
            return;
        }

        string problem = Dialogs.OpenFolder(folder, "the problem logs folder");
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
