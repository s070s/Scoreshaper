using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Which screen of the Audio area is shown while the add-on is ready: 08 choose, 09 working, or 10 the result of the finished job.</summary>
public enum AudioPage { Choose, Working, Finished }

/// <summary>
/// The Audio area: the stage list, screen 07 while the Audio Add-on is missing or damaged (AudioAddonScreen in Core decides),
/// then screen 08 (choose the sound file and what is in it) and screen 09 (the job at work, with Stop). The job part is in AudioViewModel.Job.cs.
/// </summary>
public sealed partial class AudioViewModel : ObservableObject
{
    private readonly AudioAddonScreen screen;
    private readonly Func<string> songsFolder;
    private readonly Action<string> openInEditor;
    private readonly Action browseSongsFolder;

    /// <param name="songsFolder">The songs folder, where the song of a finished job is written (in its "From audio" folder).</param>
    /// <param name="openInEditor">Opens the written song in the Editor.</param>
    /// <param name="browseSongsFolder">Asks for the songs folder (the same as the Choose button on the front page).</param>
    public AudioViewModel(
        Func<WizardSettings> currentSettings, Action saveSettings, Func<string> songsFolder, Action<string> openInEditor, Action browseSongsFolder)
    {
        this.songsFolder = songsFolder;
        this.openInEditor = openInEditor;
        this.browseSongsFolder = browseSongsFolder;
        screen = new AudioAddonScreen(AddonLocator.ForApp().Find, currentSettings, saveSettings);
        progressTimer.Tick += (_, _) => ShowProgress();
    }

    public IReadOnlyList<AudioStage> Stages => AudioAddonScreen.Stages;

    public bool ShowAddonMissing => screen.Screen != AudioScreen.Stages;

    public bool ShowChoose => !ShowAddonMissing && Page == AudioPage.Choose;

    public bool ShowWorking => !ShowAddonMissing && Page == AudioPage.Working;

    public bool ShowFinished => !ShowAddonMissing && Page == AudioPage.Finished;

    public string ProblemText => screen.ProblemText;

    public bool HasProblem => ProblemText.Length > 0;

    public string AddonTitle => screen.Title;

    public bool ShowMissingText => screen.ShowMissingText;

    /// <summary>True when a songs folder is chosen; without one the song would have no place to be saved.</summary>
    public bool HasSongsFolder => AudioSongSaver.FolderProblem(songsFolder()).Length == 0;

    public bool AsksForSongsFolder => !HasSongsFolder;

    /// <summary>The songs folder was changed in the settings: Find the notes and its line follow it.</summary>
    public void SongsFolderChanged()
    {
        OnPropertyChanged(nameof(HasSongsFolder));
        OnPropertyChanged(nameof(AsksForSongsFolder));
        FindNotesCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ChooseSongsFolder() => browseSongsFolder();

    /// <summary>The stage the list shows as now: 1 without a file, 2 with one, 3 while the job runs, 4 when it is done.</summary>
    public int CurrentStage => ShowAddonMissing ? 1 : Page switch
    {
        AudioPage.Working => 3,
        AudioPage.Finished => 4,
        _ => HasFile ? 2 : 1,
    };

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
        screen.CheckAllAgain();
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
        OnPropertyChanged(nameof(ShowChoose));
        OnPropertyChanged(nameof(ShowWorking));
        OnPropertyChanged(nameof(ShowFinished));
        OnPropertyChanged(nameof(CurrentStage));
        OnPropertyChanged(nameof(ProblemText));
        OnPropertyChanged(nameof(HasProblem));
        OnPropertyChanged(nameof(AddonTitle));
        OnPropertyChanged(nameof(ShowMissingText));
    }
}
