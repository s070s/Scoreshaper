using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Recording what is played on a MIDI keyboard into the active track (FR-N06, N16, N18, N23, N27; BR-GH4, BR-GH8, BR-GH12 to BR-GH14, BR-GH33). The rules and the
/// clock are <see cref="RollRecordingSession"/>; this part starts the song through the Editor, feeds the keyboard's events to the session, draws the notes as they
/// grow and, when the take ends, hands its one command to the Editor, so the score and the undo list change once, at the end (BR-GH21, BR-GH23).
/// While a take runs, step entry from the MIDI keyboard is paused (its switch is kept): every key is part of the take.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const string NoSongToRecord = "Open or make a song first, and show the piano roll, to record.";
    private const string NoKeyboardToRecord = "No MIDI keyboard is on. Plug one in and switch it on in Settings, MIDI input.";
    private const string RecordingStatus = "Recording: play on your MIDI keyboard. Press Stop to end the take.";
    private const string RestartedSentence = "Playing started again, so recording stopped.";
    private const string RecordToolTip = "Play the song from the cursor and record what you play on your MIDI keyboard into the active track.";
    private const string OtherSongSentence = "Another song is open now, so the take was not written.";
    private const string ClosedSongSentence = "The song was closed, so the take was not written.";
    private const string StopToolTip = "End the take and write it into the track: one undo step.";

    private readonly RollRecordingSession recording = new();

    /// <summary>True while a take runs: the record dot is lit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RecordButtonText), nameof(RecordButtonToolTip), nameof(IsTakeRunning))]
    private bool isRecording;

    /// <summary>True while a take of the roll or of the score runs: the button, its tooltip and the record dot follow it.</summary>
    public bool IsTakeRunning => TakeRules.IsRunning(host.IsScoreTakeRunning, IsRecording);

    public string RecordButtonText => IsTakeRunning ? "Stop" : "Record";

    public string RecordButtonToolTip => IsTakeRunning ? StopToolTip : RecordToolTip;

    /// <summary>The score's take started or ended.</summary>
    public void ShowTakeState()
    {
        OnPropertyChanged(nameof(IsTakeRunning));
        OnPropertyChanged(nameof(RecordButtonText));
        OnPropertyChanged(nameof(RecordButtonToolTip));
    }

    [RelayCommand]
    private void ToggleRecording()
    {
        var result = ((IRollViewHost)this).ToggleRecording();
        if (!result.Success)
        {
            host.ShowMessage(result.Message);
        }
    }

    EditResult IRollViewHost.ToggleRecording()
    {
        switch (TakeRules.OnRecord(host.IsScoreTakeRunning, recording.IsRecording, isRollShown: true))
        {
            case RecordStep.EndRollTake:
                EndRecordingByPerson();
                return EditResult.Done([]);
            case RecordStep.EndScoreTake:
                host.EndScoreTake();
                return EditResult.Done([]);
            default:
                return StartRecording();
        }
    }

    private EditResult StartRecording()
    {
        if (screen is null || !isShown || Model is null || ModelTrack < 0)
        {
            return EditResult.Refused(NoSongToRecord);
        }

        if (!MidiInputHub.Devices.Any(device => device.IsOn && device.Problem.Length == 0))
        {
            return EditResult.Refused(NoKeyboardToRecord);
        }

        if (host.WaitsForSounds(ToggleRecording))
        {
            return EditResult.Done([]);
        }

        var (play, problem) = host.PlayForRecording();
        if (play is null)
        {
            return EditResult.Refused(problem);
        }

        // The host answered with the song time heard just now; the device clock is read at once, so the two belong together.
        double clockNow = MidiInputHub.NowMilliseconds;
        var settings = MidiInputHub.Settings;
        var target = RecordingPlace()!.Value;
        var tempoMap = RollTempoMap.From(screen.Score, Model.Time);
        host.KeptTake.Clear();
        recording.Start(
            tempoMap, play.StartTick, play.StartMilliseconds, play.HeardMilliseconds, clockNow, play.SpeedPercent, target, settings.RecordOffsetMilliseconds, settings.RecordTidying,
            play.PlayOrder, play.PlaceBeforeSleep);
        midiEntry.Reset();
        chordTimer.Stop();
        MidiInputHub.DeviceLost += OnDeviceLostWhileRecording;
        IsRecording = true;
        isHovering = false;
        ShowIdleStatus();
        string warning = RollKeptTake.StartWarning(screen.Score, target, play.StartTick);
        if (warning.Length > 0)
        {
            host.ShowMessage(warning);
        }

        return EditResult.Done([]);
    }

    /// <summary>Where a take goes now: the roll's track, staff and voice, on its grid. Null while the roll shows no track.</summary>
    public RollRecordingTarget? RecordingPlace()
    {
        if (screen is null || !isShown || Model is null || ModelTrack < 0)
        {
            return null;
        }

        var step = GridStep;
        return new RollRecordingTarget(ModelTrack, StaffIndex, EditedVoice, step.Ticks, SnapsToGrid ? step.Tuplet : default, screen.Score.Tracks[ModelTrack]);
    }

    /// <summary>The person pressed Record again: the song stops, which ends the take (FR-N27); a take that is still open when nothing played is ended here.</summary>
    private void EndRecordingByPerson()
    {
        host.StopAllSound();
        FinishRecording("");
    }

    /// <summary>
    /// The song is about to be left (another song, a new song, closing it or the app): a running take ends and is written at once, not a moment later, so the
    /// question about unsaved changes that comes next counts it. No edit runs at that point, so writing now is safe.
    /// </summary>
    public void FinishRecordingNow()
    {
        if (!recording.IsRecording)
        {
            return;
        }

        MidiInputHub.DeviceLost -= OnDeviceLostWhileRecording;
        IsRecording = false;
        var result = recording.Stop(MidiInputHub.NowMilliseconds, "");

        // The take is already ended, so the stop that follows finds nothing left to finish.
        host.StopAllSound();
        WriteTake(result, screen);
    }

    /// <summary>The song stopped (the person, the end of the song, or an edit): the take ends with it (FR-N27).</summary>
    public void PlaybackStopped() => FinishRecording("");

    /// <summary>Playing started again from another place, or the speed changed: the take no longer matches the music, so it ends and keeps what was played.</summary>
    public void PlaybackRestarted() => FinishRecording(RestartedSentence);

    // BR-GH4: a keyboard that goes away ends the take cleanly and says why.
    private void OnDeviceLostWhileRecording(string sentence)
    {
        FinishRecording($"{sentence} Recording stopped.");
        host.StopAllSound();
    }

    /// <summary>Ends the take now and writes it a moment later, outside whatever edit or stop is running (writing is an edit of the song, and must not start inside another).</summary>
    private void FinishRecording(string reason)
    {
        if (!recording.IsRecording)
        {
            return;
        }

        MidiInputHub.DeviceLost -= OnDeviceLostWhileRecording;
        IsRecording = false;
        var result = recording.Stop(MidiInputHub.NowMilliseconds, reason);

        // The write runs later: by then another song may be open, or the track may have moved, so it checks both.
        var recordedScreen = screen;
        lightTimer.Dispatcher.BeginInvoke(() => WriteTake(result, recordedScreen));
    }

    private void WriteTake(RollRecordingResult result, EditorScreen? recordedScreen)
    {
        if (result.Command is null)
        {
            host.ShowMessage(result.Message);
            return;
        }

        if (screen is null)
        {
            host.ShowMessage(ClosedSongSentence);
            return;
        }

        if (!ReferenceEquals(screen, recordedScreen))
        {
            host.ShowMessage(OtherSongSentence);
            return;
        }

        var (command, problem) = result.CommandIn(screen.Score);
        if (command is null)
        {
            host.ShowMessage(problem);
            host.KeepRefusedTake(result, screen.Score);
            return;
        }

        if (!host.ApplyRollTake(command))
        {
            host.KeepRefusedTake(result, screen.Score);
            return;
        }

        string recorded = $"Recorded {NoteCountText(result.NoteCount)}.";
        host.ShowNotice(string.Join(" ", new[] { result.Message, recorded, command.Notice }.Where(text => text.Length > 0)));
    }

    /// <summary>A song was closed or the roll is going: the take is dropped without writing anything.</summary>
    private void DropRecording()
    {
        if (!recording.IsRecording)
        {
            return;
        }

        MidiInputHub.DeviceLost -= OnDeviceLostWhileRecording;
        recording.Cancel();
        IsRecording = false;
    }

    /// <summary>The notes played so far as rectangles over the roll, cut to the grid (FR-N16).</summary>
    private List<Rect> RecordedNoteAreas(Rect grid)
    {
        var areas = new List<Rect>();
        if (!recording.IsRecording)
        {
            return areas;
        }

        foreach (var note in recording.LiveNotes(MidiInputHub.NowMilliseconds))
        {
            int length = (int)Math.Max(1, note.EndTick - note.StartTick);
            var area = View.DrumRows is null ? AreaOf(note.StartTick, length, note.Pitch) : AreaOfHit(note.StartTick, note.Pitch);
            if (CutTo(area, grid) is { } shown)
            {
                areas.Add(shown);
            }
        }

        return areas;
    }
}
