using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The preview strip next to Play: the notes of the selected part and a line for the place in it. The picture is
/// made for the selected part only (at once for a single click, after a short wait while the selection changes quickly); the line follows the sound from one
/// timer that runs only while a part plays. Look-only: nothing is written anywhere.
/// </summary>
public sealed partial class MainViewModel
{
    private const string NoPartHint = "Select a part in the list to see its notes here.";
    private const string LoadingHint = "Reading the notes...";

    /// <summary>The strip's tooltip.</summary>
    public const string PreviewToolTip = "Every note of the selected part, time from left to right and pitch from low to high, " +
        "each track in its own colour. The line shows where the sound is: drag it or click anywhere to move there, " +
        "or press the Left and Right arrow keys to move one beat.";

    private const string TimeSeparator = " / ";

    /// <summary>Holding the arrow key through the list must not read a file for every row it passes.</summary>
    private static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>The line moves about 30 times a second while a part plays.</summary>
    private static readonly TimeSpan LineStep = TimeSpan.FromMilliseconds(33);

    private readonly DispatcherTimer lineTimer = new() { Interval = LineStep };
    private CancellationTokenSource? previewBuild;
    private bool windowIsMinimised;

    /// <summary>When the selection last changed; a single click reads the part at once, only quick changes wait.</summary>
    private long lastSelectionAt;

    /// <summary>The notes of the selected part; null when there is nothing to show (see PreviewHint).</summary>
    [ObservableProperty]
    private NotePreview? preview;

    /// <summary>A short sentence in place of the picture, "" while the picture is shown.</summary>
    [ObservableProperty]
    private string previewHint = NoPartHint;

    /// <summary>The place of the line in the selected part, in seconds. Where Play starts when nothing plays.</summary>
    [ObservableProperty]
    private double previewSeconds;

    /// <summary>"0:12 / 1:45", or "" without a picture.</summary>
    [ObservableProperty]
    private string previewTimeText = "";

    partial void OnSelectedResultChanged(ResultRow? value)
    {
        PreviewSeconds = 0;
        _ = ShowPreviewAsync(value);
    }

    partial void OnPreviewSecondsChanged(double value) => PreviewTimeText = PositionText(value);

    partial void OnPreviewChanged(NotePreview? value) => PreviewTimeText = PositionText(PreviewSeconds);

    /// <summary>The musician moved the line (drag, click or arrow key): the sound follows at once while it plays.</summary>
    public void SeekPreview(double seconds)
    {
        if (Preview == null)
        {
            return;
        }

        PreviewSeconds = Math.Clamp(seconds, 0, Preview.DurationSeconds);
        if (PlayingRow != null && PlayingRow == SelectedResult)
        {
            player.Seek(TimeSpan.FromSeconds(PreviewSeconds));
        }
    }

    /// <summary>A minimised window shows nothing, so the line stops moving until it is back.</summary>
    public void SetWindowMinimised(bool isMinimised)
    {
        windowIsMinimised = isMinimised;
        RefreshLineTimer();
    }

    private async Task ShowPreviewAsync(ResultRow? row)
    {
        previewBuild?.Cancel();
        previewBuild?.Dispose();
        previewBuild = null;
        long now = Environment.TickCount64;
        bool isQuickChange = now - lastSelectionAt < PreviewDelay.TotalMilliseconds;
        lastSelectionAt = now;
        Preview = null;
        if (row == null || row.WhyNotPlayable.Length > 0)
        {
            PreviewHint = row == null ? NoPartHint : row.WhyNotPlayable;
            return;
        }

        PreviewHint = LoadingHint;
        var build = new CancellationTokenSource();
        var token = build.Token;
        previewBuild = build;
        try
        {
            if (isQuickChange)
            {
                await Task.Delay(PreviewDelay, token);
            }

            IReadOnlyList<string> outputs = row.OutputPaths;
            var (notes, problem) = await Task.Run(() => ReadPreview(outputs), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            Preview = notes;
            PreviewHint = problem;
        }
        catch (OperationCanceledException)
        {
            // Another row was selected meanwhile; its own build shows the picture.
        }
    }

    private static (NotePreview? Notes, string Problem) ReadPreview(IReadOnlyList<string> outputs)
    {
        if (!PartPlayback.TryReadSong(outputs, out MidiSong? song, out string problem))
        {
            return (null, problem);
        }

        var notes = NotePreview.From(song!);
        return notes.HasNotes ? (notes, "") : (null, "This part has no notes to show.");
    }

    /// <summary>Starts the line timer while a part plays and the window is shown; stops it otherwise.</summary>
    private void RefreshLineTimer()
    {
        bool shouldRun = PlayingRow != null && !windowIsMinimised;
        if (shouldRun == lineTimer.IsEnabled)
        {
            return;
        }

        if (shouldRun)
        {
            lineTimer.Tick += OnLineTick;
            lineTimer.Start();
            return;
        }

        lineTimer.Stop();
        lineTimer.Tick -= OnLineTick;
    }

    private void OnLineTick(object? sender, EventArgs eventArgs)
    {
        if (Preview == null || PlayingRow == null || PlayingRow != SelectedResult || !player.HasSound)
        {
            return;
        }

        PreviewSeconds = Math.Min(player.Position.TotalSeconds, Preview.DurationSeconds);
    }

    /// <summary>The sound ended by itself: the line goes back to the start, so the next Play starts from the beginning.</summary>
    private void OnPlayerFinished(string problem)
    {
        if (PlayingRow == SelectedResult)
        {
            PreviewSeconds = 0;
        }

        StopPlaying(problem);
    }

    private string PositionText(double seconds)
    {
        if (Preview == null)
        {
            return "";
        }

        return Clock(seconds) + TimeSeparator + Clock(Preview.DurationSeconds);
    }

    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}
