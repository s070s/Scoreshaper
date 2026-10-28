using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Help menu: user guide, texts that ship with the program, support and About.</summary>
public sealed partial class MainViewModel
{
    private const string SupportText =
        "Questions or problems? Write through the store page where you bought ScoreShaper:\n\n" +
        "Gumroad: " + HelpTexts.GumroadPage + "\n" +
        "itch.io: " + HelpTexts.ItchPage + "\n\n" +
        "Please include:\n" +
        "- the support details below (the About window can copy them),\n" +
        "- the log.txt file from the _reports folder of the run (inside your output folder),\n" +
        "- after a \"Something went wrong\" message: the newest file in the problem logs folder.\n\n";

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

    private static void OpenProblemLogs()
    {
        string folder = CrashLog.Folder;
        System.IO.Directory.CreateDirectory(folder);
        ShowIfProblem(Dialogs.OpenFolder(folder));
    }

    private static void ShowIfProblem(string problem)
    {
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
