using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Play: listen to the selected part of the Parts list with Windows' built-in sound. One part plays at a time; the
/// same button pauses it (Play goes on from the same place) and Stop goes back to the start. Nothing is written to the output folder (every part plays from a temporary MIDI copy).
/// </summary>
public sealed partial class MainViewModel
{
    private const string PlayWord = "Play";
    private const string PauseWord = "Pause";
    private const string PickPartText = "Select a part in the list first, then press Play to hear it.";
    private static readonly string PauseText = AppKeys.WithKey("Pause the sound; Play goes on from the same place", AppKeyAction.PlayOrStop);
    public const string StopToolTip = "Stop the sound and go back to the start of the part";
    private static readonly string PlayText = AppKeys.WithKey("Hear the selected part (a quick preview, not Guitar Pro's sound)", AppKeyAction.PlayOrStop);

    private readonly SongPlayer player = new();

    /// <summary>Counts every Play and Stop, so a part that is still being prepared when the musician clicks again is dropped.</summary>
    private int playRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip), nameof(NowPlayingTitle), nameof(NowPlayingDetail))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(StopSoundCommand))]
    private ResultRow? selectedResult;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip), nameof(NowPlayingTitle), nameof(NowPlayingDetail), nameof(IsPlayingSound))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand), nameof(StopSoundCommand))]
    private ResultRow? playingRow;

    /// <summary>A plain problem sentence after a part could not be played.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NowPlayingDetail))]
    private string playProblem = "";

    /// <summary>True while the Now playing bar's button pauses the sound (its icon is Pause).</summary>
    public bool IsPlayingSound => StopsSound;

    private const string NothingSelectedText = "Nothing selected";

    /// <summary>The first line of the Now playing bar: the song that plays, else the song of the selected row.</summary>
    public string NowPlayingTitle => (PlayingRow ?? SelectedResult)?.SongName ?? NothingSelectedText;

    /// <summary>The second line: the problem of the last try, else the part and its section, else what to do first.</summary>
    public string NowPlayingDetail
    {
        get
        {
            if (PlayProblem.Length > 0)
            {
                return PlayProblem;
            }

            if (PreviewProblem.Length > 0)
            {
                return PreviewProblem;
            }

            ResultRow? row = PlayingRow ?? SelectedResult;
            return row?.NowPlayingDetail ?? "Select a part, then press Play.";
        }
    }

    /// <summary>The play icon of a row: starts that part, or pauses it when it is the one playing; another part that plays is switched to this one.</summary>
    [RelayCommand]
    private void PlayRow(ResultRow? row)
    {
        if (row == null)
        {
            return;
        }

        if (SelectedResult != row)
        {
            bool wasPlaying = PlayingRow != null;
            SelectedResult = row;
            if (wasPlaying)
            {
                // Choosing another part while one plays already switches the sound (see SwitchSoundToSelection).
                return;
            }
        }

        if (PlayCommand.CanExecute(null))
        {
            PlayCommand.Execute(null);
        }
    }

    /// <summary>Set while the selected part's file is gone from the disk: Play is off and this sentence is its tooltip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayToolTip))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    private string missingFileText = "";

    partial void OnPlayingRowChanged(ResultRow? oldValue, ResultRow? newValue)
    {
        if (oldValue != null)
        {
            oldValue.IsPlaying = false;
        }

        if (newValue != null)
        {
            newValue.IsPlaying = true;
        }

        RefreshLineTimer();
        FollowControlsRow();
    }

    /// <summary>The button stops the sound when the selected part is the one playing (or nothing is selected).</summary>
    private bool StopsSound => PlayingRow != null && (SelectedResult == null || SelectedResult == PlayingRow);

    public string PlayButtonText => StopsSound ? PauseWord : PlayWord;

    /// <summary>Why Play is off, or what it does.</summary>
    public string PlayToolTip
    {
        get
        {
            if (StopsSound)
            {
                return PauseText;
            }

            if (SelectedResult == null)
            {
                return PickPartText;
            }

            if (SelectedResult.WhyNotPlayable.Length > 0)
            {
                return SelectedResult.WhyNotPlayable;
            }

            return MissingFileText.Length > 0 ? MissingFileText : PlayText;
        }
    }

    private bool CanPlay() => StopsSound || (SelectedResult != null && SelectedResult.WhyNotPlayable.Length == 0 && MissingFileText.Length == 0);

    /// <summary>
    /// A click on another part while one plays is a clear request: the old sound stops at once and the sound switches to
    /// the new part as soon as the selection has settled (a part that cannot be played just leaves the sound off, its
    /// reason shows in the Now playing bar).
    /// </summary>
    private void SwitchSoundToSelection(ResultRow? row)
    {
        if (PlayingRow == null || row == null || row == PlayingRow)
        {
            return;
        }

        // The old sound stops now; the new part starts once the selection has settled (see ShowPreviewAsync).
        switchPending = row.WhyNotPlayable.Length == 0;
        StopPlaying("");
    }

    /// <summary>Plays the selected part, or stops the sound. A part saved only as Guitar Pro is converted off the window's thread.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay), AllowConcurrentExecutions = true)]
    private async Task PlayAsync()
    {
        switchPending = false;
        if (StopsSound)
        {
            // Pause: the line stays where it is, so Play goes on from there.
            StopPlaying("");
            return;
        }

        ResultRow? row = SelectedResult;
        if (row == null)
        {
            return;
        }

        StopPlaying("");
        PerfLog.PlayRequested("Practice play");
        await StartPlayAsync(row);
    }

    /// <summary>Stops the sound and puts the line back at 0:00, so the next Play starts from the beginning.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void StopSound()
    {
        switchPending = false;
        StopPlaying("");
        PreviewSeconds = 0;
    }

    // A part can sound while no row is selected: after a new run, or when the filter hides its row.
    private bool CanStop() => PlayingRow != null || SelectedResult != null;

    /// <summary>Makes the practice file of the row (speed, count-in and loop as chosen now) and starts it; the previous sound must have been stopped.</summary>
    private async Task StartPlayAsync(ResultRow row, bool withCountIn = true)
    {
        int request = playRequest;
        PlayingRow = row;
        IReadOnlyList<string> outputs = row.OutputPaths;
        PracticeRequest practice = CurrentPracticeRequest();
        askedLoop = IsLooping ? MarkedBars : null;
        var (prepared, result, problem, sound) = await Task.Run(() =>
        {
            bool ok = PracticePlayback.TryPrepare(outputs, practice, out PracticeResult? made, out string reason);
            // The sound is read here too: reading it on the window's thread held the window for the length of the song's parsing.
            return (ok, made, reason, ok ? SongPlayer.ReadTimeline(made!.Midi) : null);
        });

        if (request != playRequest)
        {
            // The musician stopped or chose another part meanwhile.
            return;
        }

        if (!prepared)
        {
            StopPlaying(problem);
            return;
        }

        // The line may have been moved while nothing played: the sound starts from there.
        double startSeconds = controlsRow == row ? PreviewSeconds : 0;
        activeTimeMap = new PracticeTimeMap(practice.SpeedPercent);
        activeLoop = result!.Loop;
        TimeSpan start = PracticeStart(result, startSeconds);
        CountIn? countIn = withCountIn ? PracticePlayback.CountInAt(result, practice, start) : null;
        if (sound is null)
        {
            // The bytes could not be read: the player says so.
            player.Play(result.Midi, start, result.Loop?.Start, result.Loop?.End);
        }
        else
        {
            player.Play(sound, start, [], result.Loop?.Start, result.Loop?.End, countIn: countIn, endOfMusic: result.EndOfMusicMilliseconds);
        }

        // This sound has started, so a Play after Pause goes on from the line again.
        playsFromLoopStart = false;
        MarkStarted(GetStartedStep.PlayPart);
    }

    private void StopPlaying(string problem)
    {
        playRequest++;
        player.Stop();
        activeLoop = null;
        askedLoop = null;
        activeTimeMap = new PracticeTimeMap(PracticeSpeeds.FullSpeed);
        PlayingRow = null;
        PlayProblem = problem;
    }
}
