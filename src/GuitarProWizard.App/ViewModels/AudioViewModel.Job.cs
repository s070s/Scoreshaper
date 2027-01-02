using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Screens 08 and 09: the chosen sound file and what is in it, then the job that runs off the window's thread and can be stopped.</summary>
public sealed partial class AudioViewModel
{
    private static readonly TimeSpan ProgressTick = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer progressTimer = new() { Interval = ProgressTick };
    private AwakeClock jobClock = new();
    private CancellationTokenSource? cancellation;
    private AudioProgress progress = new(AudioKind.Guitar);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChoose), nameof(ShowWorking), nameof(ShowFinished), nameof(CurrentStage))]
    private AudioPage page = AudioPage.Choose;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFile), nameof(ShowDropText), nameof(FileName), nameof(CurrentStage), nameof(ChooseButtonText))]
    [NotifyCanExecuteChangedFor(nameof(FindNotesCommand))]
    private string soundFilePath = "";

    [ObservableProperty]
    private string lengthText = "";

    /// <summary>One plain sentence on screen 08 when the file is not a sound file or the last job failed; "" otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChoiceProblem))]
    private string choiceProblem = "";

    [ObservableProperty]
    private string selectedInstrument = AudioChoice.InstrumentNames[0];

    /// <summary>The Chords card's instrument box (Guitar or Piano); a box of its own, so the One instrument box keeps its choice.</summary>
    [ObservableProperty]
    private string selectedChordInstrument = AudioChoice.ChordInstrumentNames[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOneInstrument), nameof(IsChords), nameof(IsDrums), nameof(ShowSingleInstrumentBox), nameof(CheckLine))]
    private AudioCard card = AudioCard.OneInstrument;

    [ObservableProperty]
    private IReadOnlyList<StepRow> stepRows = [];

    [ObservableProperty]
    private int percent;

    [ObservableProperty]
    private string timeLeftText = "";


    public IReadOnlyList<string> InstrumentNames => AudioChoice.InstrumentNames;

    public IReadOnlyList<string> ChordInstrumentNames => AudioChoice.ChordInstrumentNames;

    /// <summary>The Guitar, Bass, Voice box shows for One instrument and Drums (where it is disabled); the Guitar, Piano box replaces it for Chords.</summary>
    public bool ShowSingleInstrumentBox => Card != AudioCard.Chords;

    /// <summary>The line under the choices; for Drums it says no checking comes first.</summary>
    public string CheckLine => AudioChoice.CheckLineFor(IsDrums);

    public bool HasFile => SoundFilePath.Length > 0;

    public bool ShowDropText => !HasFile;

    public bool HasChoiceProblem => ChoiceProblem.Length > 0;

    public string FileName => Path.GetFileName(SoundFilePath);

    public string ChooseButtonText => HasFile ? "Change" : "Choose";

    public string WorkingTitle => $"Finding the notes in {FileName}";

    // The cards are radio buttons: a card that is unchecked writes false back, which must not choose anything.
    public bool IsOneInstrument
    {
        get => Card == AudioCard.OneInstrument;
        set => ChooseCard(AudioCard.OneInstrument, value);
    }

    public bool IsChords
    {
        get => Card == AudioCard.Chords;
        set => ChooseCard(AudioCard.Chords, value);
    }

    public bool IsDrums
    {
        get => Card == AudioCard.Drums;
        set => ChooseCard(AudioCard.Drums, value);
    }

    private void ChooseCard(AudioCard chosen, bool isChecked)
    {
        if (isChecked)
        {
            Card = chosen;
        }
    }

    [RelayCommand]
    private void Choose()
    {
        string? path = Dialogs.PickSoundFile(HasFile ? Path.GetDirectoryName(SoundFilePath) ?? "" : "");
        if (path is not null)
        {
            _ = SetFileAsync(path);
        }
    }

    /// <summary>A sound file dropped on the screen; <paramref name="moreSentence"/> says that other files were left ("" for one file).</summary>
    public void DropFile(string path, string moreSentence)
    {
        // The file is taken or refused before the first wait, so the sentence can join what was said about it.
        _ = SetFileAsync(path);
        // A file that was refused shows its refusal and not that line.
        if (ChoiceProblem.Length == 0)
        {
            ChoiceProblem = moreSentence;
        }
    }

    /// <summary>Takes the chosen file away; Start over on the result screen uses it (screen 08 has no button for it, Change replaces the file).</summary>
    private void ClearFile()
    {
        SoundFilePath = "";
        LengthText = "";
        ChoiceProblem = "";
    }

    private bool CanFindNotes() => HasFile && HasSongsFolder;

    [RelayCommand(CanExecute = nameof(CanFindNotes))]
    private async Task FindNotesAsync()
    {
        if (screen.Addon is not { } addon || Page != AudioPage.Choose)
        {
            return;
        }

        string path = SoundFilePath;
        string limitProblem = await Task.Run(() => new AudioSongSaver().LimitProblem(path));
        if (limitProblem.Length > 0)
        {
            ChoiceProblem = limitProblem;
            return;
        }

        AudioKind kind = AudioChoice.KindFor(Card, Card == AudioCard.Chords ? SelectedChordInstrument : SelectedInstrument);
        using var jobCancellation = new CancellationTokenSource();
        cancellation = jobCancellation;
        CancellationToken stop = jobCancellation.Token;
        progress = new AudioProgress(kind);
        // A clock that stands still while the PC sleeps: hours of sleep are no work.
        jobClock = new AwakeClock();
        ChoiceProblem = "";
        SavedNotice = "";
        Result = null;
        SaveProblem = "";
        ShowProgress();
        Page = AudioPage.Working;
        progressTimer.Start();
        StayAwake.Wishes.BeginWork();

        // Progress<T> is made here, on the window's thread, so each report arrives on it; the job itself runs on another thread.
        AudioProgress running = progress;
        var reporter = new Progress<AudioStep>(step =>
        {
            if (running == progress && Page == AudioPage.Working)
            {
                running.Apply(step, jobClock.Elapsed);
                ShowProgress();
            }
        });

        try
        {
            // The result screen builds the song (it writes and reopens it to prove it), so it is made off the window's thread too.
            var finished = await Task.Run(() => new AudioResultScreen(addon.Transcribe(path, kind, reporter, stop), kind, path), stop);
            ShowProgress();
            ShowResult(finished, jobClock.Elapsed);
            Page = AudioPage.Finished;
        }
        catch (OperationCanceledException)
        {
            SavedNotice = AudioChoice.StoppedText;
            Page = AudioPage.Choose;
        }
        catch (InvalidDataException error)
        {
            // Only the unexpected failure needs its cause kept; the other sentences say what is wrong.
            if (error.Message == AudioFailures.Unexpected)
            {
                CrashLog.Write(error, "Audio job");
            }

            // A sentence about the add-on itself goes to its problem screen (with Check again); the others stay on screen 08.
            if (screen.ShowJobProblem(error.Message))
            {
                ShowScreen();
            }
            else
            {
                ChoiceProblem = error.Message;
            }

            Page = AudioPage.Choose;
        }
        catch (Exception error)
        {
            // Any other failure: back on screen 08 with one sentence, never stuck on the working screen.
            CrashLog.Write(error, "Audio job");
            ChoiceProblem = AudioFailures.Unexpected;
            Page = AudioPage.Choose;
        }
        finally
        {
            StayAwake.Wishes.EndWork();
            progressTimer.Stop();
            cancellation = null;
        }
    }

    [RelayCommand]
    private void Stop() => cancellation?.Cancel();


    private async Task SetFileAsync(string path)
    {
        if (!AudioChoice.IsSoundFile(path))
        {
            ChoiceProblem = AudioChoice.Refused(path, AudioFailures.UnknownFormat, SoundFilePath, AudioChoice.StillChosen);
            return;
        }

        if (!File.Exists(path))
        {
            ChoiceProblem = AudioChoice.Refused(path, AudioChoice.NotFound, SoundFilePath, AudioChoice.StillChosen);
            return;
        }

        ChoiceProblem = "";
        SoundFilePath = path;
        LengthText = "";
        TimeSpan? length = await SoundLength.ReadAsync(path);

        // The musician may have chosen another file while Windows read this one.
        if (SoundFilePath == path && length is TimeSpan known)
        {
            LengthText = AudioChoice.LengthText(known);
        }
    }

    private void ShowProgress()
    {
        TimeSpan now = jobClock.Elapsed;
        StepRows = progress.Rows.ToList();
        Percent = progress.Percent(now);
        TimeLeftText = progress.TimeLeftText(now);
        OnPropertyChanged(nameof(WorkingTitle));
    }
}
