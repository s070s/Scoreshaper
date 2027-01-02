using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Screen 10: what the finished job found, the tempo and key to confirm, and Check the notes or Later, which write the song once (the logic is in AudioResultScreen).</summary>
public sealed partial class AudioViewModel
{
    /// <summary>The finished job as screen 10 shows it; null before a job has finished.</summary>
    [ObservableProperty]
    private AudioResultScreen? result;

    [ObservableProperty]
    private string tookText = "";

    /// <summary>One plain sentence on screen 10 when the song could not be written; "" otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveProblem))]
    private string saveProblem = "";

    /// <summary>One plain sentence on screen 08 that says where the last song was written; "" otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSavedNotice))]
    private string savedNotice = "";

    /// <summary>True while a Half / Double change builds the song again; the tempo buttons are disabled then.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TempoIdle))]
    [NotifyCanExecuteChangedFor(nameof(CheckNotesCommand))]
    [NotifyCanExecuteChangedFor(nameof(LaterCommand))]
    private bool tempoBusy;

    public bool TempoIdle => !TempoBusy;

    public bool HasSaveProblem => SaveProblem.Length > 0;

    public bool HasSavedNotice => SavedNotice.Length > 0;

    public string ResultTitle => Result?.Title ?? "";

    public string OpenButtonText => Result?.OpenButtonText ?? AudioResultScreen.CheckButton;

    public int NotesFound => Result?.NotesFound ?? 0;

    public int NotesSure => Result?.NotesSure ?? 0;

    public int NotesToCheck => Result?.NotesToCheck ?? 0;

    /// <summary>The sentence about notes left out of the song, shown under the three numbers; "" when none were.</summary>
    public string LeftOutNotice => Result?.LeftOutNotice ?? "";

    public bool HasLeftOutNotice => LeftOutNotice.Length > 0;

    /// <summary>The line about a low sample rate, shown above the tempo; "" for any other file.</summary>
    public string LowSampleRateNotice => Result?.LowSampleRateNotice ?? "";

    public bool HasLowSampleRateNotice => LowSampleRateNotice.Length > 0;

    /// <summary>The line about a file with more than two channels; "" for one or two.</summary>
    public string ManyChannelsNotice => Result?.ManyChannelsNotice ?? "";

    public bool HasManyChannelsNotice => ManyChannelsNotice.Length > 0;

    public string TempoLine => $"Tempo: {Result?.TempoText}";

    public string FoundTempoNumber => Result?.FoundTempoNumber ?? "";

    /// <summary>The line next to the tempo when the add-on is not sure of it; "" when it is sure.</summary>
    public string TempoNote => Result?.TempoNote ?? "";

    public bool HasTempoNote => TempoNote.Length > 0;

    public string TimeSignatureLine => Result is null ? "" : $"Time signature: {Result.TimeSignatureNames[Result.TimeSignatureIndex].Replace(" (found)", "", StringComparison.Ordinal)}";

    /// <summary>The names the time signature list shows, the one found marked.</summary>
    public IReadOnlyList<string> TimeSignatureNames => Result?.TimeSignatureNames ?? [];

    public string TimeSignatureNote => Result?.TimeSignatureNote ?? "";

    public bool HasTimeSignatureNote => TimeSignatureNote.Length > 0;

    public string KeyLine => Result?.KeyText ?? "";

    public string KeyHint => Result?.KeyHint ?? "";

    public string SaveLine => Result?.SaveLineFor(songsFolder()) ?? "";


    /// <summary>0 = Half, 1 = the tempo found, 2 = Double, as the segments are in a row.</summary>
    public int TempoIndex
    {
        get => (int)(Result?.Tempo ?? AudioTempo.Found);
        set
        {
            if (Result is null || TempoBusy || value < 0 || value > (int)AudioTempo.Double)
            {
                return;
            }

            _ = ChooseTempoAsync(Result, (AudioTempo)value);
        }
    }

    /// <summary>The place of the chosen time signature in <see cref="TimeSignatureNames"/>.</summary>
    public int TimeSignatureIndex
    {
        get => Result?.TimeSignatureIndex ?? 0;
        set
        {
            if (Result is null || TempoBusy || value < 0 || value >= TimeSignatureNames.Count)
            {
                return;
            }

            _ = ChooseTimeSignatureAsync(Result, value);
        }
    }

    private async Task ChooseTimeSignatureAsync(AudioResultScreen screenResult, int index)
    {
        TempoBusy = true;
        try
        {
            string problem = await screenResult.ChooseTimeSignatureAsync(index);
            if (screenResult == Result)
            {
                SaveProblem = problem;
            }
        }
        catch (Exception error)
        {
            CrashLog.Write(error, "Audio time signature");
            SaveProblem = AudioFailures.Unexpected;
        }
        finally
        {
            TempoBusy = false;
            ShowChoices();
        }
    }

    private async Task ChooseTempoAsync(AudioResultScreen screenResult, AudioTempo tempo)
    {
        TempoBusy = true;
        try
        {
            string problem = await screenResult.ChooseTempoAsync(tempo);
            if (screenResult == Result)
            {
                SaveProblem = problem;
            }
        }
        catch (Exception error)
        {
            CrashLog.Write(error, "Audio tempo");
            SaveProblem = AudioFailures.Unexpected;
        }
        finally
        {
            TempoBusy = false;
            ShowChoices();
        }
    }

    /// <summary>The key shown in the box: the chosen or suggested one, "" when it is not clear.</summary>
    public string SelectedKey
    {
        get => Result?.PickedKey?.Text ?? "";
        set
        {
            // The list of keys is not announced again here: replacing it while the box is choosing from it would break the choice.
            if (Result is not null && Result.ChooseKey(value))
            {
                OnPropertyChanged(nameof(KeyLine));
                OnPropertyChanged(nameof(KeyHint));
                OnPropertyChanged(nameof(SelectedKey));
            }
        }
    }

    private void ShowResult(AudioResultScreen screenResult, TimeSpan took)
    {
        Result = screenResult;
        TookText = $"Took {TimeEstimator.FormatDuration(took)}";
        SaveProblem = "";
        // The list itself is announced once per result: replacing it while a choice is being made would break the choice.
        OnPropertyChanged(nameof(TimeSignatureNames));
        ShowChoices();
    }

    private void ShowChoices()
    {
        // Half, Double and the time signature build the song again, so its counts, title and button can change.
        OnPropertyChanged(nameof(ResultTitle));
        OnPropertyChanged(nameof(OpenButtonText));
        OnPropertyChanged(nameof(NotesFound));
        OnPropertyChanged(nameof(NotesSure));
        OnPropertyChanged(nameof(NotesToCheck));
        OnPropertyChanged(nameof(TempoLine));
        OnPropertyChanged(nameof(FoundTempoNumber));
        OnPropertyChanged(nameof(TempoNote));
        OnPropertyChanged(nameof(HasTempoNote));
        OnPropertyChanged(nameof(TempoIndex));
        OnPropertyChanged(nameof(TimeSignatureLine));
        OnPropertyChanged(nameof(TimeSignatureIndex));
        OnPropertyChanged(nameof(TimeSignatureNote));
        OnPropertyChanged(nameof(HasTimeSignatureNote));
        OnPropertyChanged(nameof(KeyLine));
        OnPropertyChanged(nameof(KeyHint));
        OnPropertyChanged(nameof(SelectedKey));
        OnPropertyChanged(nameof(SaveLine));
        OnPropertyChanged(nameof(LeftOutNotice));
        OnPropertyChanged(nameof(HasLeftOutNotice));
        OnPropertyChanged(nameof(LowSampleRateNotice));
        OnPropertyChanged(nameof(HasLowSampleRateNotice));
        OnPropertyChanged(nameof(ManyChannelsNotice));
        OnPropertyChanged(nameof(HasManyChannelsNotice));
    }

    /// <summary>Writes the song and opens it in the Editor to check the unsure notes.</summary>
    [RelayCommand(CanExecute = nameof(TempoIdle))]
    private void CheckNotes()
    {
        string? path = Leave();
        if (path is not null)
        {
            openInEditor(path);
        }
    }

    /// <summary>Writes the song and stays on screen 08; the song waits in the songs folder, out of runs while it has unchecked notes.</summary>
    [RelayCommand(CanExecute = nameof(TempoIdle))]
    private void Later() => Leave();

    /// <summary>Back to screen 08 with no file chosen; nothing is written.</summary>
    [RelayCommand]
    private void StartOver()
    {
        Result = null;
        ClearFile();
        Page = AudioPage.Choose;
    }

    /// <summary>Leaves screen 10: the one write of the song. Returns its path, or null (with the sentence on screen 10) when it could not be written.</summary>
    private string? Leave()
    {
        if (Result is null || TempoBusy)
        {
            return null;
        }

        var saved = Result.Leave(songsFolder());
        if (!saved.Saved)
        {
            SaveProblem = saved.Problem;
            return null;
        }

        string toCheck = Result.NotesToCheck == 0 ? "" : " It stays out of runs until its notes are checked.";
        SavedNotice = $"Saved {Path.GetFileName(saved.Path)} in {AudioChoice.SavePlace}.{toCheck}";
        StartOver();
        return saved.Path;
    }
}
