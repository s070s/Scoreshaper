using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Sound page of All settings: Windows' sound (simple) or ScoreShaper's own (fuller), and the sound bank it plays. Like the MIDI input page it is not part of
/// SettingsViewModel, so it never marks a preset as changed; it saves the settings itself at each choice.
/// </summary>
public sealed partial class SoundViewModel : ObservableObject
{
    public const string BuiltInBankName = "ScoreShaper's own sound bank (GeneralUser GS)";

    private const string CheckingSentence = "Checking the sound bank…";
    private const string BuiltInChosenSentence = "ScoreShaper's own sound bank is used from the next Play.";

    private readonly Func<SoundSettings> settingsOf;
    private readonly Action saveSettings;

    public SoundViewModel(Func<SoundSettings> settingsOf, Action saveSettings)
    {
        this.settingsOf = settingsOf;
        this.saveSettings = saveSettings;
        SoundDevice.Notice += ShowNotice;
    }

    /// <summary>The line under the choices: what was just chosen, or why a bank was refused or Windows' sound plays; "" before anything happened.</summary>
    [ObservableProperty]
    private string message = "";

    /// <summary>The sound as the index of the segmented switch: 0 Windows (simple), 1 ScoreShaper (fuller).</summary>
    public int EngineIndex
    {
        get => (int)settingsOf().Engine;
        set
        {
            var engine = (SoundEngine)value;
            if (engine == settingsOf().Engine)
            {
                return;
            }

            settingsOf().Engine = engine;
            saveSettings();
            SoundDevice.ChoiceChanged();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsBankUsed));
        }
    }

    /// <summary>The bank rows do nothing while Windows' sound is chosen, so they are greyed.</summary>
    public bool IsBankUsed => settingsOf().Engine == SoundEngine.ScoreShaper;

    /// <summary>The bank in use: the app's own, or the name of the chosen file (with a note when the file is gone).</summary>
    public string BankText
    {
        get
        {
            SoundSettings sound = settingsOf();
            if (sound.UsesBuiltInBank)
            {
                return BuiltInBankName;
            }

            string name = Path.GetFileName(sound.BankPath);
            return File.Exists(sound.BankPath) ? name : $"{name} (the file is not there any more)";
        }
    }

    /// <summary>The own bank can be put back only while another one is chosen.</summary>
    public bool CanUseBuiltIn => !settingsOf().UsesBuiltInBank;

    /// <summary>The page came on screen: it shows what the settings say now.</summary>
    public void ShowChoice()
    {
        OnPropertyChanged(nameof(EngineIndex));
        OnPropertyChanged(nameof(IsBankUsed));
        OnPropertyChanged(nameof(BankText));
        OnPropertyChanged(nameof(CanUseBuiltIn));
    }

    [RelayCommand]
    private async Task ChooseBank()
    {
        if (Dialogs.PickSoundBank() is not { } path)
        {
            return;
        }

        Message = CheckingSentence;
        // The whole file is read to see that it works, which takes a moment: not on the window's thread.
        string problem = await Task.Run(() => SampledSynth.ProblemOf(path));
        if (problem.Length > 0)
        {
            Message = problem;
            return;
        }

        settingsOf().BankPath = path;
        saveSettings();
        ShowChoice();
        Message = $"{Path.GetFileName(path)} is used from the next Play.";
    }

    [RelayCommand]
    private void UseBuiltInBank()
    {
        settingsOf().BankPath = "";
        saveSettings();
        ShowChoice();
        Message = BuiltInChosenSentence;
    }

    /// <summary>A sentence from the sound (any thread): the page shows it, so a problem is read where the choice is made.</summary>
    private void ShowNotice(string sentence)
    {
        if (sentence.Length > 0)
        {
            Application.Current?.Dispatcher.BeginInvoke(() => Message = sentence);
        }
    }
}
