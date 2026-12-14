using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Help menu: user guide, texts that ship with the program, support and About.</summary>
public sealed partial class MainViewModel
{
    [RelayCommand]
    private void OpenGuide() => ShowIfProblem(HelpTexts.OpenGuide());

    /// <summary>The Editor chapter of the guide.</summary>
    [RelayCommand]
    private void OpenEditorGuide() => ShowIfProblem(HelpTexts.OpenGuide(GuideLink.EditorChapter));

    /// <summary>F1: the guide at the chapter of the area on show (the Settings reference chapter while All settings shows, the Piano roll chapter while the roll has the keyboard, else the Editor or Audio input chapter there, else the top).</summary>
    [RelayCommand]
    private void OpenGuideHere() => ShowIfProblem(HelpTexts.OpenGuide(ChapterOfSelectedArea()));

    private string ChapterOfSelectedArea() => SelectedArea switch
    {
        AppArea.Editor => Editor.ShowsRoll && Editor.PianoRoll.HasKeyboard ? GuideLink.PianoRollChapter : GuideLink.EditorChapter,
        AppArea.Audio => GuideLink.AudioChapter,
        _ => "",
    };

    [RelayCommand]
    private void ShowQuickStart()
    {
        // The link comes after the first paragraph, so it is seen without scrolling.
        var extras = new PageExtras { Links = [new PageLink("Open the full user guide", OpenGuide)], LinksAfterBlock = 1 };
        Dialogs.ShowText("Quick start", HelpTexts.Read(HelpTexts.QuickStart), extras);
    }

    /// <summary>Ctrl+F1 (and Ctrl+/): the list of keys.</summary>
    [RelayCommand]
    private void ShowShortcuts() => Dialogs.ShowShortcuts();

    [RelayCommand]
    private void ShowChangelog() => Dialogs.ShowText("What's new", HelpTexts.Read(HelpTexts.Changelog));

    [RelayCommand]
    private void ShowLicense() => Dialogs.ShowText("Licence agreement", HelpTexts.Read(HelpTexts.License));

    [RelayCommand]
    private void ShowNotices() => Dialogs.ShowText("Third-party notices", HelpTexts.Read(HelpTexts.Notices));

    [RelayCommand]
    private void ShowSupport() => SupportPage.Show();

    [RelayCommand]
    private void ShowAbout() => Dialogs.ShowAbout();

    /// <summary>The demo's "Buy the full version" button.</summary>
    [RelayCommand]
    private void BuyFullVersion() => ShowIfProblem(HelpTexts.OpenWithWindows(ProductInfo.StoreLink));

    /// <summary>The Product page entry in the Help menu.</summary>
    [RelayCommand]
    private void OpenProductPage() => ShowIfProblem(HelpTexts.OpenWithWindows(HelpTexts.ItchPage));

    private static void ShowIfProblem(string problem)
    {
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
