using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Audio area: the stage list, and screen 07 while the Audio Add-on is missing or damaged. AudioAddonScreen (Core) decides which.</summary>
public sealed partial class AudioViewModel : ObservableObject
{
    private readonly AudioAddonScreen screen;

    public AudioViewModel(Func<WizardSettings> currentSettings, Action saveSettings)
    {
        screen = new AudioAddonScreen(AddonLocator.ForApp().Find, currentSettings, saveSettings);
    }

    public IReadOnlyList<string> StageNames => AudioAddonScreen.StageNames;

    public bool ShowAddonMissing => screen.Screen != AudioScreen.Stages;

    public string ProblemText => screen.ProblemText;

    public bool HasProblem => ProblemText.Length > 0;

    /// <summary>Looks for the add-on the first time the area is shown.</summary>
    public void Shown()
    {
        if (!screen.HasChecked)
        {
            screen.CheckOnce();
            ShowScreen();
        }
    }

    [RelayCommand]
    private void CheckAgain()
    {
        screen.Check();
        ShowScreen();
    }

    [RelayCommand]
    private void OpenDownloadPage()
    {
        string problem = HelpTexts.OpenWithWindows(AudioAddonScreen.DownloadUrl);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    private void ShowScreen()
    {
        OnPropertyChanged(nameof(ShowAddonMissing));
        OnPropertyChanged(nameof(ProblemText));
        OnPropertyChanged(nameof(HasProblem));
    }
}
