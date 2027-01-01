using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Help;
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
    private const string LoadingHint = "Reading the notes…";
    private const string NoPictureHint = "No picture for this part.";
    private const string JumpHint = "Click to jump";

    /// <summary>Set when a click on another part while one plays asks the sound to switch; the switch waits for the debounce of ShowPreviewAsync, so holding an arrow key through the list prepares only the last part.</summary>
    private bool switchPending;

    /// <summary>The strip's tooltip.</summary>
    public const string PreviewToolTip = "Every note of the selected part, one colour per track; click to jump, drag to mark bars to practise, arrow keys move one beat, Shift and an arrow key mark bars.";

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

    /// <summary>When the file of the shown picture was written, to see a later save.</summary>
    private DateTime? pictureWrittenAt;

    /// <summary>The notes of the selected part; null when there is nothing to show (see PreviewHint).</summary>
    [ObservableProperty]
    private NotePreview? preview;

    /// <summary>A short sentence in place of the picture, "" while the picture is shown.</summary>
    [ObservableProperty]
    private string previewHint = NoPartHint;

    /// <summary>The plain sentence that says why the selected part shows no picture ("" when there is no problem); shown in the Now playing bar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NowPlayingDetail))]
    private string previewProblem = "";

    /// <summary>The other columns of the selected row, for the details strip under the table.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedDetails), nameof(SelectedDetailsHelp))]
    private IReadOnlyList<DetailLine> selectedDetails = [];

    /// <summary>All lines of the details strip for a screen reader, which is otherwise only told the strip's name.</summary>
    public string SelectedDetailsHelp => SpokenLines.Join(SelectedDetails.Select(line => line.ToString()));

    public bool HasSelectedDetails => SelectedDetails.Count > 0;

    /// <summary>The tracks of the selected part that have notes, with the colour number the strip draws them in (the legend of the strip's tooltip).</summary>
    [ObservableProperty]
    private IReadOnlyList<PreviewTrack> previewTracks = [];

    /// <summary>The place of the line in the selected part, in seconds. Where Play starts when nothing plays.</summary>
    [ObservableProperty]
    private double previewSeconds;

    /// <summary>"0:12 / 1:45", or "" without a picture.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewStatusText))]
    private string previewTimeText = "";

    /// <summary>"Bar 12, beat 3" over the time, or "" without a picture.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewStatusText))]
    private string previewBarText = "";

    /// <summary>What a screen reader is told about the strip: the bar and beat, then the time.</summary>
    public string PreviewStatusText => StripWords.Status(PreviewBarText, PreviewTimeText);

    /// <summary>The row the marked bars, the line and the picture belong to: the chosen one, else the playing one.</summary>
    private ResultRow? controlsRow;

    /// <summary>True while the playing part starts again, when no row plays for a moment.</summary>
    private bool isRestartingPart;

    partial void OnSelectedResultChanged(ResultRow? value)
    {
        PlayProblem = "";
        SelectedDetails = value?.Details() ?? [];
        RefreshRowMenu();
        SwitchSoundToSelection(value);
        FollowControlsRow();
    }

    /// <summary>Empties the controls only when their row really changes: a search that hides the chosen row leaves a playing part its loop.</summary>
    private void FollowControlsRow()
    {
        ResultRow? row = PracticeRow.Of(SelectedResult, PlayingRow, controlsRow, isRestartingPart);
        if (row == controlsRow)
        {
            return;
        }

        controlsRow = row;
        MarkedBars = null;
        PreviewSeconds = 0;
        _ = ShowPreviewAsync(row);
    }

    partial void OnPreviewSecondsChanged(double value)
    {
        PreviewTimeText = PositionText(value);
        PreviewBarText = BarText(value);
    }

    partial void OnPreviewChanged(NotePreview? value)
    {
        PreviewTimeText = PositionText(PreviewSeconds);
        PreviewBarText = BarText(PreviewSeconds);
        OnPropertyChanged(nameof(PreviewJumpHint));
    }

    /// <summary>"Click to jump" next to the time while the strip shows a picture, so the buyer knows it can be clicked.</summary>
    public string PreviewJumpHint => Preview == null ? "" : JumpHint;

    /// <summary>The musician moved the line (drag, click or arrow key): the sound follows at once while it plays.</summary>
    public void SeekPreview(double seconds)
    {
        if (Preview == null)
        {
            return;
        }

        PreviewSeconds = Math.Clamp(seconds, 0, Preview.DurationSeconds);
        if (PlayingRow != null && PlayingRow == controlsRow)
        {
            player.Seek(activeTimeMap.ToPractice(PreviewSeconds));
        }
    }

    /// <summary>A minimised window shows nothing, so the line stops moving until it is back.</summary>
    public void SetWindowMinimised(bool isMinimised)
    {
        windowIsMinimised = isMinimised;
        RefreshLineTimer();
        Editor.SetWindowMinimised(isMinimised);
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
        PreviewTracks = [];
        PreviewProblem = "";
        MissingFileText = "";
        if (row == null)
        {
            switchPending = false;
            PreviewHint = NoPartHint;
            return;
        }

        if (row.HasParts)
        {
            // A song row has no notes of its own: its parts do.
            switchPending = false;
            PreviewHint = NoPartHint;
            return;
        }

        if (row.WhyNotPlayable.Length > 0)
        {
            switchPending = false;
            PreviewHint = NoPictureHint;
            PreviewProblem = row.WhyNotPlayable;
            return;
        }

        PreviewHint = LoadingHint;
        var build = new CancellationTokenSource();
        var token = build.Token;
        previewBuild = build;
        try
        {
            // A sound that waits to switch also waits out the debounce: the first row of a held key is not the last one.
            if (isQuickChange || switchPending)
            {
                await Task.Delay(PreviewDelay, token);
            }

            if (switchPending && !token.IsCancellationRequested)
            {
                switchPending = false;
                _ = PlayAsync();
            }

            IReadOnlyList<string> outputs = row.OutputPaths;
            // The time is taken before the file is read, so a save during the reading is seen later.
            var (writtenAt, (notes, tracks, problem, isMissing)) = await Task.Run(() => (PartPlayback.WriteTimeOf(outputs), ReadPreview(outputs)), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            pictureWrittenAt = writtenAt;

            PreviewTracks = tracks;
            Preview = notes;
            PreviewHint = problem.Length > 0 ? NoPictureHint : "";
            PreviewProblem = problem;
            MissingFileText = isMissing ? problem : "";
        }
        catch (OperationCanceledException)
        {
            // Another row was selected meanwhile; its own build shows the picture.
        }
    }

    /// <summary>Back on the Start page: the selected part may have been changed and saved in the Editor meanwhile.</summary>
    private void ShowPreviewAgainWhenItsFileChanged()
    {
        if (SelectedResult is { HasParts: false, WhyNotPlayable.Length: 0 } row
            && PartPlayback.IsPictureOld(pictureWrittenAt, PartPlayback.WriteTimeOf(row.OutputPaths)))
        {
            _ = ShowPreviewAsync(row);
        }
    }

    private static (NotePreview? Notes, IReadOnlyList<PreviewTrack> Tracks, string Problem, bool IsMissing) ReadPreview(IReadOnlyList<string> outputs)
    {
        if (!PartPlayback.TryReadSong(outputs, out MidiSong? song, out var playedBars, out string problem))
        {
            // The row has a music file on its list (WhyNotPlayable was ""), so no chosen file means it is gone from the disk.
            bool isMissing = PartPlayback.ChooseFile(outputs) == null;
            return (null, [], problem, isMissing);
        }

        var notes = NotePreview.From(song!, playedBars);
        if (!notes.HasNotes)
        {
            return (null, [], "This part has no notes to show.", false);
        }

        return (notes, TracksWithNotes(song!), "", false);
    }

    /// <summary>The tracks that have notes, named for the legend; a track without a name is "Track 3" by its place in the song.</summary>
    private static List<PreviewTrack> TracksWithNotes(MidiSong song)
    {
        var tracks = new List<PreviewTrack>();
        for (int index = 0; index < song.Parts.Count; index++)
        {
            if (song.Parts[index].Notes.Count == 0)
            {
                continue;
            }

            string name = song.Parts[index].Name.Trim();
            tracks.Add(new PreviewTrack(index, name.Length > 0 ? name : $"Track {index + 1}"));
        }

        return tracks;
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
        if (Preview == null || PlayingRow == null || PlayingRow != controlsRow || !player.HasSound)
        {
            return;
        }

        LoopBackWhenDue();
        PreviewSeconds = Math.Min(activeTimeMap.ToStripSeconds(player.Position), Preview.DurationSeconds);
    }

    /// <summary>The sound ended by itself: the line goes back to the start, so the next Play starts from the beginning.</summary>
    private void OnPlayerFinished(string problem)
    {
        if (PlayingRow == controlsRow)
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

    private string BarText(double seconds)
    {
        if (Preview == null)
        {
            return "";
        }

        return Preview.PlaceText(seconds);
    }

    private static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return time.TotalHours >= 1
            ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }
}
