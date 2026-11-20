using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Play: listen to the selected part of the Parts list with Windows' built-in sound. One part plays at a time; the
/// same button stops it. Nothing is written to the output folder (every part plays from a temporary MIDI copy).
/// </summary>
public sealed partial class MainViewModel
{
    private const string PlayWord = "Play";
    private const string StopWord = "Stop";
    private const string PickPartText = "Select a part in the list first, then press Play to hear it.";
    private const string StopText = "Stop the sound.";
    private const string PlayText = "Hear the selected part with Windows' simple built-in sound (not Guitar Pro's sound). The Space key does the same.";

    private readonly PartPlayer player = new();

    /// <summary>Counts every Play and Stop, so a part that is still being prepared when the musician clicks again is dropped.</summary>
    private int playRequest;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip), nameof(NowPlayingTitle), nameof(NowPlayingDetail))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    private ResultRow? selectedResult;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip), nameof(PlayStatus), nameof(NowPlayingTitle), nameof(NowPlayingDetail), nameof(IsPlayingSound))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    private ResultRow? playingRow;

    /// <summary>A plain problem sentence after a part could not be played.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayStatus), nameof(NowPlayingDetail))]
    private string playProblem = "";

    /// <summary>True while the Now playing bar's button stops the sound (its icon is Stop).</summary>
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

    /// <summary>The play icon of a row: starts that part, or stops it when it is the one playing; another part that plays is switched to this one.</summary>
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
    }

    /// <summary>The button stops the sound when the selected part is the one playing (or nothing is selected).</summary>
    private bool StopsSound => PlayingRow != null && (SelectedResult == null || SelectedResult == PlayingRow);

    public string PlayButtonText => StopsSound ? StopWord : PlayWord;

    /// <summary>Why Play is off, or what it does.</summary>
    public string PlayToolTip
    {
        get
        {
            if (StopsSound)
            {
                return StopText;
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

    /// <summary>The one place for messages: "Playing: song, part 2" while a part plays, else the problem of the last try, else why the selected part shows no picture.</summary>
    public string PlayStatus
    {
        get
        {
            if (PlayingRow != null)
            {
                return $"Playing: {PlayingRow.PlayName}";
            }

            return PlayProblem.Length > 0 ? PlayProblem : PreviewProblem;
        }
    }

    private bool CanPlay() => StopsSound || (SelectedResult != null && SelectedResult.WhyNotPlayable.Length == 0 && MissingFileText.Length == 0);

    /// <summary>
    /// A click on another part while one plays is a clear request: the old sound stops at once and the sound switches to
    /// the new part as soon as the selection has settled (a part that cannot be played just leaves the sound off, its
    /// reason shows in the message place).
    /// </summary>
    private void SwitchSoundToSelection(ResultRow? row)
    {
        if (PlayingRow == null || row == null || row == PlayingRow)
        {
            return;
        }

        // The old sound stops now; the new part starts once the selection has settled (see ShowPreviewAsync).
        StopPlaying("");
        switchPending = row.WhyNotPlayable.Length == 0;
    }

    /// <summary>Plays the selected part, or stops the sound. A part saved only as Guitar Pro is converted off the window's thread.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay), AllowConcurrentExecutions = true)]
    private async Task PlayAsync()
    {
        switchPending = false;
        if (StopsSound)
        {
            StopPlaying("");
            // After Stop the line is back at 0:00; a place the musician picks while nothing plays is where Play starts.
            PreviewSeconds = 0;
            return;
        }

        ResultRow? row = SelectedResult;
        if (row == null)
        {
            return;
        }

        StopPlaying("");
        int request = playRequest;
        PlayingRow = row;
        IReadOnlyList<string> outputs = row.OutputPaths;
        var (prepared, midi, problem) = await Task.Run(() =>
        {
            bool ok = PartPlayback.TryPrepare(outputs, out PlayableMidi? playable, out string reason);
            return (ok, playable, reason);
        });

        if (request != playRequest)
        {
            // The musician stopped or chose another part meanwhile.
            midi?.Dispose();
            return;
        }

        if (!prepared)
        {
            StopPlaying(problem);
            return;
        }

        // The line may have been moved while nothing played: the sound starts from there.
        double startSeconds = SelectedResult == row ? PreviewSeconds : 0;
        player.Play(midi!, TimeSpan.FromSeconds(startSeconds));
    }

    private void StopPlaying(string problem)
    {
        playRequest++;
        player.Stop();
        PlayingRow = null;
        PlayProblem = problem;
    }
}
