using System.Globalization;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The audio file a song plays along with (Play menu, Add audio file…, or a file dropped on the Editor): kept per song file (BackingAudioStore), read on a pool thread, played
/// on its own output beside the song after the count-in (BackingAudioPlayer), with a waveform strip under the overview and an Audio card in the track strip.
/// </summary>
public sealed partial class EditorViewModel
{
    private const int WaveformCheckMilliseconds = 250;
    private const int MostWaveformChecks = 40;
    private const int FullVolumePercent = 100;

    private readonly BackingAudioStore backingAudioStore = BackingAudioStore.Store;
    private readonly BackingAudioPlayer backingPlayer = new();
    private readonly DispatcherTimer waveformTimer = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(WaveformCheckMilliseconds) };
    private BackingAudioEntry? backingEntry;
    /// <summary>The remembered audio of the open song whose file was not found: its start is offered when the file is picked again.</summary>
    private BackingAudioEntry? missingEntry;
    /// <summary>The audio taken off last from the open song, by Remove or for another file: its start is offered when that file is added again.</summary>
    private BackingAudioEntry? takenOffEntry;
    private BackingAudioData? backingData;
    private CancellationTokenSource? backingLoad;
    /// <summary>The file that is being read now, or null.</summary>
    private BackingAudioRead? backingRead;
    /// <summary>The song goes on that was started while its audio file was not there: it keeps its speed.</summary>
    private bool playStartedBeforeAudio;
    private int waveformChecks;

    /// <summary>The waveform of the audio file: the loudest sample of every 20 ms (empty while no audio file is added).</summary>
    [ObservableProperty]
    private IReadOnlyList<float> waveformPeaks = [];

    /// <summary>Where each written bar starts and ends the first time it is played, in seconds (empty until the song's sound is made).</summary>
    [ObservableProperty]
    private IReadOnlyList<(double Start, double End)?> waveformBars = [];

    /// <summary>The offset of the audio file in seconds (where the file's start sits, counted from bar 1).</summary>
    [ObservableProperty]
    private double waveformOffset;

    /// <summary>The volume of the Audio row in the track strip, 0 to 100 (this session only).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackingVolumeText))]
    private int backingVolume = FullVolumePercent;

    /// <summary>Mute of the Audio row (this session only).</summary>
    [ObservableProperty]
    private bool backingMuted;

    /// <summary>The strip under the overview and the Audio row show only while an audio file is added.</summary>
    public bool HasBackingAudio => backingEntry is not null;

    public string BackingName => backingEntry is { } entry ? Path.GetFileName(entry.Path) : "";

    public string BackingNameTip => backingEntry is { } entry ? $"{BackingAudioText.NameTip}\nFile: {entry.Path}\n{BackingAudioStore.StartText(entry.OffsetSeconds)}." : "";

    public string BackingVolumeText => BackingVolume.ToString(CultureInfo.InvariantCulture);

    /// <summary>The speed list works only while no audio file is added (the audio plays at 100% only).</summary>
    public bool CanChangeSpeed => !HasBackingAudio;

    /// <summary>The tooltip of the speed list: the usual one, or why it is off.</summary>
    public string SpeedTip => HasBackingAudio ? BackingAudioText.SpeedOff : SpeedToolTip;

    public const string BackingMuteTip = BackingAudioText.MuteTip;

    public const string BackingVolumeTip = BackingAudioText.VolumeTip;

    public const string BackingRemoveTip = BackingAudioText.RemoveTip;

    partial void OnBackingVolumeChanged(int value) => backingPlayer.Volume = Math.Clamp(value, 0, FullVolumePercent) / (float)FullVolumePercent;

    partial void OnBackingMutedChanged(bool value) => backingPlayer.IsMuted = value;

    /// <summary>The song file's path the audio is kept under; "" for a song that is not saved yet (its audio is not remembered).</summary>
    private string SongFilePath => openSong?.FilePath ?? "";

    /// <summary>Play menu, Add audio file…: picks the file, asks where it starts, reads it (and its waveform) on a pool thread and adds it to the song.</summary>
    private void AddBackingAudio()
    {
        if (screen is null)
        {
            Message = EditorMenuBar.NeedsSongReason;
            return;
        }

        string folder = backingEntry is { } entry ? Path.GetDirectoryName(entry.Path) ?? "" : ExportFolder();
        if (Dialogs.PickBackingAudioFile(folder) is { } path)
        {
            AddBackingAudioFile(path);
        }
    }

    /// <summary>The dropped file is played along with when it is a WAV, MP3, FLAC or M4A file (the window of the offset follows).</summary>
    private void AddBackingAudioFile(string path)
    {
        if (screen is null)
        {
            Message = BackingAudioText.NeedsSong;
            return;
        }

        double? seconds = Dialogs.AskAudioOffset(Path.GetFileName(path), BackingAudioStore.OfferedStart(backingEntry, missingEntry, takenOffEntry, path), "Add");
        if (seconds is { } offset)
        {
            _ = LoadBackingAudioAsync(path, offset, isNew: true);
        }
    }

    /// <summary>The name of the audio file and its start in the Audio row: asks the offset again.</summary>
    [RelayCommand]
    private void ChangeBackingOffset()
    {
        if (backingEntry is not { } entry)
        {
            return;
        }

        if (Dialogs.AskAudioOffset(Path.GetFileName(entry.Path), entry.OffsetSeconds, "OK") is not { } seconds || seconds == entry.OffsetSeconds)
        {
            return;
        }

        // The window let a read that was running finish: the start typed was for the file that was there before.
        if (!BackingAudioStore.IsSameEntry(entry, backingEntry))
        {
            Message = BackingAudioText.ReplacedMeanwhile;
            return;
        }

        backingEntry = entry with { OffsetSeconds = seconds };
        backingAudioStore.Save(SongFilePath, entry.Path, seconds);
        WaveformOffset = seconds;
        OnPropertyChanged(nameof(BackingNameTip));
        RestartIfPlaying();
    }

    [RelayCommand]
    private void RemoveBackingAudio()
    {
        if (backingEntry is not { } entry || !Dialogs.Ask(BackingAudioText.RemoveQuestion(entry.OffsetSeconds), "Remove audio"))
        {
            return;
        }

        if (!BackingAudioStore.IsSameEntry(entry, backingEntry))
        {
            Message = BackingAudioText.ReplacedMeanwhile;
            return;
        }

        takenOffEntry = entry;
        backingAudioStore.Remove(SongFilePath);
        ForgetBackingAudio();
        ShowNotice(BackingAudioText.Removed);
        RestartIfPlaying();
    }

    /// <summary>Opening a song: the audio file it played along with last time is read again; a missing file is said in the status line and the song opens without it.</summary>
    private void RestoreBackingAudio(string songPath)
    {
        ForgetBackingAudio();
        takenOffEntry = null;
        if (backingAudioStore.Load(songPath) is not { } entry)
        {
            return;
        }

        if (!File.Exists(entry.Path))
        {
            missingEntry = entry;
            ShowNotice(BackingAudioText.NotFound(Path.GetFileName(entry.Path)));
            return;
        }

        _ = LoadBackingAudioAsync(entry.Path, entry.OffsetSeconds, isNew: false);
    }

    /// <summary>
    /// Reads the file on a pool thread. A file that cannot be read gives its plain sentence and the song plays without it; one that was added just now is remembered only when it was read.
    /// A newer read, or a closed or other song, drops the result of an older one.
    /// </summary>
    private async Task LoadBackingAudioAsync(string path, double offsetSeconds, bool isNew)
    {
        backingLoad?.Cancel();
        var source = new CancellationTokenSource();
        backingLoad = source;
        var read = new BackingAudioRead(path, offsetSeconds, isNew);
        backingRead = read;
        if (read.LineAtStart(Message) is { } line)
        {
            ShowNotice(line);
        }

        string problem = "";
        BackingAudioData? data = null;
        try
        {
            data = await Task.Run(() => BackingAudioFile.Load(path, BackingAudioFile.SpeakersSampleRate(), source.Token), source.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (InvalidDataException error)
        {
            problem = error.Message;
        }
        catch (OutOfMemoryException)
        {
            problem = BackingAudioText.TooLong;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            problem = SoundFileFailures.WhyNotOpened(path) ?? AudioFailures.Damaged;
        }
        catch (Exception error)
        {
            // Else the line "Reading…" would stay for ever.
            CrashLog.Write(error, "reading an added audio file");
            problem = AudioFailures.Unexpected;
        }

        if (source.IsCancellationRequested || screen is null)
        {
            return;
        }

        backingRead = null;
        Message = read.LineAfter(Message);
        if (data is null)
        {
            Message = AudioChoice.Refused(path, problem, backingEntry?.Path ?? "", AudioChoice.StillPlays);
            if (read.AfterFailure(backingEntry, backingAudioStore.Load(SongFilePath), File.Exists) is { } again)
            {
                _ = LoadBackingAudioAsync(again.Path, again.OffsetSeconds, again.IsNew);
            }

            return;
        }

        UseBackingAudio(data, offsetSeconds, isNew);
    }

    private void UseBackingAudio(BackingAudioData data, double offsetSeconds, bool isNew)
    {
        var read = new BackingAudioRead(data.Path, offsetSeconds, isNew);
        double start = read.StartToUse(backingEntry);
        if (backingEntry is { } replaced && replaced.Path != data.Path)
        {
            takenOffEntry = replaced;
        }

        backingData = data;
        backingEntry = new BackingAudioEntry(data.Path, start);
        if (isNew)
        {
            backingAudioStore.Save(SongFilePath, data.Path, offsetSeconds);
            ShowNotice(BackingAudioText.Added(Path.GetFileName(data.Path)));
        }

        WaveformPeaks = data.Peaks;
        WaveformOffset = start;
        ShowBackingAudioState();
        RequestWaveformBars();
        if (read.RestartsSong)
        {
            RestartIfPlaying();
        }
    }

    /// <summary>Lets go of the audio file without forgetting it in the settings (another song opens, the song closes, or the file is removed after its entry was).</summary>
    private void ForgetBackingAudio()
    {
        backingLoad?.Cancel();
        backingLoad = null;
        if (backingRead is { } read)
        {
            Message = read.LineAfter(Message);
        }

        backingRead = null;
        waveformTimer.Stop();
        backingPlayer.Stop();
        (backingEntry, backingData, missingEntry) = (null, null, null);
        // Mute and the volume last until the song is closed, not until the app is.
        BackingVolume = FullVolumePercent;
        BackingMuted = false;
        WaveformPeaks = [];
        WaveformBars = [];
        WaveformOffset = 0;
        ShowBackingAudioState();
    }

    private void ShowBackingAudioState()
    {
        OnPropertyChanged(nameof(HasBackingAudio));
        OnPropertyChanged(nameof(BackingName));
        OnPropertyChanged(nameof(BackingNameTip));
        OnPropertyChanged(nameof(CanChangeSpeed));
        OnPropertyChanged(nameof(SpeedTip));
        OnPropertyChanged(nameof(PlaySpeedPercent));
    }

    /// <summary>A song or a copy saved to a file takes its audio file there too, and a file that is saved over loses the audio of the old song.</summary>
    private void KeepBackingAudioFor(string openedPath, string savedPath) =>
        backingAudioStore.SongSaved(openedPath, savedPath, BackingAudioRead.EntryToKeep(backingEntry, backingRead));

    /// <summary>Asks for the times of the bars (the song's sound is made ahead if it is not); the strip is drawn when they are there. Checks a few times a second, then gives up.</summary>
    private void RequestWaveformBars()
    {
        if (!HasBackingAudio || transport is null)
        {
            return;
        }

        transport.PrepareAheadInBackground();
        waveformChecks = 0;
        waveformTimer.Start();
    }

    private void OnWaveformTick()
    {
        waveformChecks++;
        if (transport?.BarTimes() is { } bars)
        {
            WaveformBars = bars;
            waveformTimer.Stop();
            // The counter's time was 0:00 until now.
            if (transport.IsPlaying != true)
            {
                ShowCounter(transport.CounterAtCursor(PlaySpeedPercent));
            }
        }
        else if (!HasBackingAudio || waveformChecks >= MostWaveformChecks)
        {
            waveformTimer.Stop();
        }
    }

    /// <summary>
    /// Before a play: opens the audio output when an audio file is added and read. Returns what to run at the moment the song's sound starts (the audio begins then), or null
    /// when the song plays without audio, with the sentence in the status line.
    /// </summary>
    private Action? PrepareBackingAudio(PlayStart start)
    {
        if (backingEntry is not { } entry || backingData is not { } data)
        {
            string waiting = BackingAudioRead.SentenceAtPlay(backingRead, isReady: false);
            if (waiting.Length > 0)
            {
                ShowNotice(waiting);
            }

            return null;
        }

        string problem = backingPlayer.Prepare(data, ShowNotice);
        if (problem.Length == 0)
        {
            return () => BeginBackingAudio(start, data);
        }

        if (problem == BackingAudioPlayer.DifferentRate)
        {
            // The speakers play at another rate than the one the file was read for: it is read again for them, and plays from the next Play.
            // While a new file is being read, the old one is not read again: that would stop the new one.
            ShowNotice(backingRead is { IsNew: true } ? BackingAudioRead.SentenceAtPlay(backingRead, isReady: false) : problem);
            // A read that runs goes on: starting it again would only make it take longer.
            if (backingRead is null)
            {
                _ = LoadBackingAudioAsync(data.Path, entry.OffsetSeconds, isNew: false);
            }

            return null;
        }

        Message = problem;
        return null;
    }

    /// <summary>
    /// The song's sound has started: the audio starts too. Its first frame is the song's time at which the audio output was opened, so the count-in is silent and the first note and
    /// the audio's frame for it are heard together; a note about it goes in sound.log (the two delays and what the audio's own delay cut from its start).
    /// </summary>
    private void BeginBackingAudio(PlayStart start, BackingAudioData data)
    {
        if (backingEntry is not { } entry)
        {
            return;
        }

        double engineDelay = SoundDevice.EngineDelayMilliseconds;
        double audioLatency = backingPlayer.LatencyMilliseconds;
        double firstFrame = BackingAudioTiming.FirstFrameMilliseconds(start.Milliseconds, start.CountIn?.LengthMilliseconds ?? 0, engineDelay, audioLatency);
        backingPlayer.Begin(new BackingAudioCursor(data.SampleRate, data.Frames, entry.OffsetSeconds, start.Milliseconds, firstFrame, start.Loop, start.Until));
        string line = SoundLog.AudioLineOf(DateTime.Now, Path.GetFileName(entry.Path), entry.OffsetSeconds, engineDelay, audioLatency, BackingAudioTiming.StartCutMilliseconds(engineDelay, audioLatency));
        _ = Task.Run(() => SoundLog.WriteAudio(CrashLog.Folder, line));
    }
}
