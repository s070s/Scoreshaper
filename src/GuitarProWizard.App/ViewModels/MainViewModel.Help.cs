using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Help menu: user guide, texts that ship with the program, support and About.</summary>
public sealed partial class MainViewModel
{
    private const string SupportText =
        "Questions or problems? Write to me through the store page where you got ScoreShaper (links below). I reply within 1 week.\n\n" +
        "Gumroad: " + HelpTexts.GumroadPage + "\n" +
        "itch.io: " + HelpTexts.ItchPage + "\n\n" +
        "Please include:\n" +
        "- the support details below (the About window can copy them),\n" +
        "- the log.txt and report.csv files of the run: open the newest folder inside _reports (its name is the date and time),\n" +
        "  which is inside your save folder,\n" +
        "- after a \"ScoreShaper hit a problem\" message: the newest file in the problem logs folder.\n\n";

    [RelayCommand]
    private void OpenGuide() => ShowIfProblem(HelpTexts.OpenGuide());

    [RelayCommand]
    private void ShowQuickStart() => Dialogs.ShowText("Quick start", HelpTexts.Read(HelpTexts.QuickStart));

    [RelayCommand]
    private void ShowChangelog() => Dialogs.ShowText("What's new", HelpTexts.Read(HelpTexts.Changelog));

    [RelayCommand]
    private void ShowLicense() => Dialogs.ShowText("License agreement", HelpTexts.Read(HelpTexts.License));

    [RelayCommand]
    private void ShowNotices() => Dialogs.ShowText("Third-party notices", HelpTexts.Read(HelpTexts.Notices));

    [RelayCommand]
    private void ShowSupport() =>
        Dialogs.ShowText("Support", SupportText + HelpTexts.SupportDetails(), "Open problem logs", OpenProblemLogs);

    [RelayCommand]
    private void ShowAbout() => Dialogs.ShowAbout();

    /// <summary>The demo's "Buy the full version" button.</summary>
    [RelayCommand]
    private void BuyFullVersion() => ShowIfProblem(HelpTexts.OpenWithWindows(ProductInfo.StoreLink));

    /// <summary>The Product page entry in the Help menu.</summary>
    [RelayCommand]
    private void OpenProductPage() => ShowIfProblem(HelpTexts.OpenWithWindows(HelpTexts.GumroadPage));

    private static void OpenProblemLogs()
    {
        string folder = CrashLog.Folder;
        bool hasLogs = System.IO.Directory.Exists(folder) && System.IO.Directory.EnumerateFileSystemEntries(folder).Any();
        if (!hasLogs)
        {
            Dialogs.ShowMessage("No problems have been logged.");
            return;
        }

        ShowIfProblem(Dialogs.OpenFolder(folder, "the problem logs folder"));
    }

    private static void ShowIfProblem(string problem)
    {
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
