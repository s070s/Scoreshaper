using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Sound page of All settings: Windows' sound (simple) or ScoreShaper's own (fuller), and the sound bank it plays. Like the MIDI input page it is not part of
/// SettingsViewModel, so it never marks a preset as changed; it saves the settings itself at each choice.
/// </summary>
public sealed partial class SoundViewModel : ObservableObject
{
    public const string BuiltInBankName = "ScoreShaper's own sound bank (GeneralUser GS)";

    private readonly Func<SoundSettings> settingsOf;
    private readonly Action saveSettings;
    private readonly SoundBankChoice bankChoice;
    private readonly SoundPageLine line = new();

    public SoundViewModel(Func<SoundSettings> settingsOf, Action saveSettings)
    {
        this.settingsOf = settingsOf;
        this.saveSettings = saveSettings;
        // The whole file is read to see that it works, which takes a moment: not on the window's thread.
        bankChoice = new SoundBankChoice(settingsOf, saveSettings, path => Task.Run(() => SampledSynth.ProblemOf(path)));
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
            line.SoundSwitched();
            Message = line.Text;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BankText));
        }
    }

    /// <summary>The bank in use: the app's own, or the name of the chosen file (with a note when the file is gone).</summary>
    public string BankText
    {
        get
        {
            SoundSettings sound = settingsOf();
            string name = sound.UsesBuiltInBank ? BuiltInBankName : NameOfFile(sound.BankPath);
            return SoundBankFile.InUseText(name, sound.Engine);
        }
    }

    /// <summary>The own bank can be put back only while another one is chosen.</summary>
    public bool CanUseBuiltIn => !settingsOf().UsesBuiltInBank;

    /// <summary>The page came on screen: it shows what the settings say now.</summary>
    public void ShowChoice()
    {
        line.PageShown();
        Message = line.Text;
        OnPropertyChanged(nameof(EngineIndex));
        OnPropertyChanged(nameof(BankText));
        OnPropertyChanged(nameof(CanUseBuiltIn));
    }

    /// <summary>All settings were reset: a bank that is still being checked is not taken any more, and the page shows the fresh choice.</summary>
    public void ShowReset()
    {
        bankChoice.DropCheck();
        line.Clear();
        ShowChoice();
    }

    [RelayCommand]
    private async Task ChooseBank()
    {
        if (Dialogs.PickSoundBank() is not { } path)
        {
            return;
        }

        line.BankIsChecked();
        Message = line.Text;
        if (await bankChoice.Choose(path) is { } sentence)
        {
            ShowAnswer(sentence);
        }
    }

    [RelayCommand]
    private void UseBuiltInBank()
    {
        ShowAnswer(bankChoice.UseBuiltIn());
    }

    private void ShowAnswer(string sentence)
    {
        ShowChoice();
        line.BankAnswered(sentence);
        Message = line.Text;
    }

    private static string NameOfFile(string bankPath)
    {
        string name = Path.GetFileName(bankPath);
        return File.Exists(bankPath) ? name : $"{name} (the file is not there any more)";
    }

    /// <summary>A sentence from the sound (any thread): the page shows it, so a problem is read where the choice is made.</summary>
    private void ShowNotice(string sentence)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            line.SoundSaid(sentence, SampledSound.LoadingSentence);
            Message = line.Text;
        });
    }
}
