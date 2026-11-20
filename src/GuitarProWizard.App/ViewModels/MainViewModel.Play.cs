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
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    private ResultRow? selectedResult;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayButtonText), nameof(PlayToolTip), nameof(PlayStatus))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    private ResultRow? playingRow;

    /// <summary>A plain problem sentence after a part could not be played.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayStatus))]
    private string playProblem = "";

    partial void OnPlayingRowChanged(ResultRow? value) => RefreshLineTimer();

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

            return SelectedResult.WhyNotPlayable.Length > 0 ? SelectedResult.WhyNotPlayable : PlayText;
        }
    }

    /// <summary>"Playing: song, part 2" while a part plays, or the problem of the last try.</summary>
    public string PlayStatus => PlayingRow != null ? $"Playing: {PlayingRow.PlayName}" : PlayProblem;

    private bool CanPlay() => StopsSound || (SelectedResult != null && SelectedResult.WhyNotPlayable.Length == 0);

    /// <summary>Plays the selected part, or stops the sound. A part saved only as Guitar Pro is converted off the window's thread.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay), AllowConcurrentExecutions = true)]
    private async Task PlayAsync()
    {
        if (StopsSound)
        {
            StopPlaying("");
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
