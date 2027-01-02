using System.Windows.Threading;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The MIDI keyboard in the score (SS-ED4-MIDIKEY-STEP, SS-ED4-MIDIKEY-RECORD): the Note menu's MIDI keyboard line turns step entry on (the roll's Keyboard entry is the same switch),
/// the keys held together become one chord in the cursor's beat (<see cref="MidiKeyEntry"/>), and the Play menu's Record records a take like the roll does, written after Stop.
/// The sound of a played key is the hub's live voice (the active track's instrument). While the piano roll is on screen it takes the keyboard itself, so the two never enter twice.
/// </summary>
public sealed partial class EditorViewModel
{
    private const int DrumChannel = 9;
    private const string ChordNameStart = "Chord ";
    private const string MidiEntryOff = "Played keys no longer enter notes.";
    private const string NoSongToRecord = "Open or make a song first, to record.";
    private const string RecordingStatus = "Recording: play on your MIDI keyboard. Press Stop to end the take; the notes appear then.";
    private const string TakeRestartedSentence = "Playing started again, so recording stopped.";
    private const string TakeOtherSongSentence = "Another song is open now, so the take was not written.";
    private const string TakeClosedSongSentence = "The song was closed, so the take was not written.";

    // No time window: a beat is entered when every key is up. A drum track goes by time instead, and the timer closes its window.
    private readonly RollMidiStepEntry midiKeys = new(RollMidiStepEntry.NoWindow);
    private readonly DispatcherTimer midiChordTimer = new() { Interval = TimeSpan.FromMilliseconds(RollMidiStepEntry.ChordWindowMilliseconds) };
    private readonly RollRecordingSession scoreTake = new();
    private bool isHeldChordShown;
    private string heldChordLine = "";

    /// <summary>Played keys enter notes (Note menu, MIDI keyboard); remembered. The piano roll's Keyboard entry is the same switch.</summary>
    public bool MidiKeyboardEntry
    {
        get => editorSettings().MidiKeyboardEntry;
        set
        {
            if (editorSettings().MidiKeyboardEntry == value)
            {
                return;
            }

            editorSettings().MidiKeyboardEntry = value;
            saveSettings();
            midiKeys.Reset();
            OnPropertyChanged();
            ShowNotice(value ? KeySentences.MidiEntryOnFor(ShowsRoll, MidiInputHub.WhyNoKeyboard()) : MidiEntryOff);
        }
    }

    private void StartMidiKeyboard()
    {
        midiChordTimer.Tick += (_, _) => EnterOpenDrumChord();
        MidiInputHub.EventReceived += QueueScoreMidiEvent;
        MidiInputHub.DeviceLost += OnMidiKeyboardLost;
        MidiInputHub.KeysLetGo += ForgetHeldScoreKeys;
    }

    private void StopMidiKeyboard()
    {
        midiChordTimer.Stop();
        MidiInputHub.EventReceived -= QueueScoreMidiEvent;
        MidiInputHub.DeviceLost -= OnMidiKeyboardLost;
        MidiInputHub.KeysLetGo -= ForgetHeldScoreKeys;
        scoreTake.Cancel();
    }

    /// <summary>Gives the MIDI keyboard the sound of the score's active track (the drum kit on channel 10 for a drum track); the roll does it itself while it is on screen.</summary>
    private void PublishScoreVoice()
    {
        if (ShowsRoll)
        {
            return;
        }

        if (screen is null)
        {
            MidiInputHub.SetVoice(null);
            return;
        }

        var track = screen.Score.Tracks[screen.Cursor.Track];
        bool isDrums = track.Staves[0].IsPercussion;
        var sound = SoundInForce.At(track, SoundInForce.TickAt(screen.Score, screen.Cursor.Bar, screen.Cursor.CurrentBeat));
        int channel = isDrums ? DrumChannel : (int)track.PlaybackInfo.PrimaryChannel;
        MidiInputHub.SetVoice(new LiveVoice(
            channel, sound.Program, isDrums, RollDrumRows.EdgeKeysOf(track.Staves[0]), sound.Levels.ChannelVolume, sound.Levels.ChannelPan));
    }

    // ----- Step entry -----

    // Runs on a Windows thread: the event goes to the window's thread in the order it came, where the song is used.
    private void QueueScoreMidiEvent(MidiInputEvent played) => playTimer.Dispatcher.BeginInvoke(() => HandleScoreMidiEvent(played));

    private void HandleScoreMidiEvent(MidiInputEvent played)
    {
        // A take hears every key, also when the roll was switched to meanwhile.
        scoreTake.Feed(played);
        bool entersNotes = TakeRules.EntersPlayedKeys(pageIsShown, !Dialogs.IsModalWindowOpen, IsTakeRunning);
        if (screen is null || ShowsRoll || (!entersNotes && !IsTakeRunning))
        {
            midiKeys.Reset();
            return;
        }

        midiKeys.IsOn = MidiKeyboardEntry && entersNotes && !IsOpening;
        if (!midiKeys.IsOn)
        {
            // Forgets an open chord; the held keys are still tracked for the chord's name.
            midiKeys.Flush();
        }

        midiKeys.IsDrumTrack = screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsPercussion;
        var chord = midiKeys.Accept(played);
        if (played.Kind != MidiInputKind.Sustain)
        {
            ShowHeldChord();
        }

        if (chord is not null)
        {
            EnterPlayedChord(chord);
        }

        TimeDrumChord(isNewChord: chord is not null);
    }

    /// <summary>Runs the window of an open drum chord from its first hit; no other chord needs the timer.</summary>
    private void TimeDrumChord(bool isNewChord)
    {
        if (!midiKeys.IsDrumTrack || !midiKeys.HasOpenChord)
        {
            midiChordTimer.Stop();
        }
        else if (isNewChord || !midiChordTimer.IsEnabled)
        {
            midiChordTimer.Stop();
            midiChordTimer.Start();
        }
    }

    private void EnterOpenDrumChord()
    {
        midiChordTimer.Stop();
        EnterHeldMidiChord();
    }

    /// <summary>A rest (the R key or the Rest button) while keys are held: the chord played so far is entered first, then the rest.</summary>
    private void EnterHeldMidiChord()
    {
        if (screen is null || ShowsRoll || midiKeys.Flush() is not { } chord)
        {
            return;
        }

        EnterPlayedChord(chord);
    }

    /// <summary>Writes the chord at the cursor. The person who played along while the song played is told why the music stopped.</summary>
    private void EnterPlayedChord(IReadOnlyList<PlayedKey> chord)
    {
        bool wasPlaying = transport?.IsPlaying == true;
        var result = RunShownEdit(song => toolbar!.SayingTheEntry(() => MidiKeyEntry.EnterChord(song, chord)));
        string notice = KeySentences.AfterPlayedChord(wasPlaying && transport?.IsPlaying == false, result.Success);
        if (notice.Length > 0)
        {
            ShowNotice(notice);
        }
    }

    /// <summary>Shows the name of the chord held on the MIDI keyboard in the message line; when the keys are let go the line is cleared again.</summary>
    private void ShowHeldChord()
    {
        if (screen is null)
        {
            return;
        }

        var bars = screen.Score.MasterBars;
        int keySignature = screen.Cursor.Bar < bars.Count ? (int)bars[screen.Cursor.Bar].KeySignature : 0;
        // On a drum track each key is a drum, so the keys make no chord.
        bool isDrums = screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsPercussion;
        string name = isDrums ? "" : midiKeys.Held.ChordName([], keySignature);
        if (name.Length > 0)
        {
            isHeldChordShown = true;
            heldChordLine = ChordNameStart + name;
            ShowNotice(heldChordLine);
            return;
        }

        if (isHeldChordShown)
        {
            isHeldChordShown = false;
            // A sentence written while the keys were held stays.
            if (Message == heldChordLine)
            {
                Message = "";
            }
        }
    }

    /// <summary>No key counts as held any more: its key-up will not come, or it belongs to the song that was on screen before.</summary>
    private void ForgetHeldScoreKeys()
    {
        midiKeys.Reset();
        midiChordTimer.Stop();
        isHeldChordShown = false;
    }

    /// <summary>A keyboard went away (the hub has let go of every held note and said so in the message line): no key is held now, and a take ends cleanly (BR-GH4).</summary>
    private void OnMidiKeyboardLost(string sentence)
    {
        ForgetHeldScoreKeys();
        if (scoreTake.IsRecording)
        {
            FinishScoreTake($"{sentence} Recording stopped.");
            StopAllSound();
        }
    }

    // ----- Record -----

    /// <summary>The Play menu's Record: starts a take from the cursor, or ends the one that runs. With the roll on screen the roll's own Record does it.</summary>
    private void ToggleScoreRecording()
    {
        if (screen is null)
        {
            ShowMessage(NoSongToRecord);
            return;
        }

        switch (TakeRules.OnRecord(scoreTake.IsRecording, PianoRoll.IsRecording, ShowsRoll))
        {
            case RecordStep.EndScoreTake:
                EndScoreTake();
                return;
            case RecordStep.StartInScore:
                StartScoreTake();
                return;
            default:
                PianoRoll.ToggleRecordingCommand.Execute(null);
                return;
        }
    }

    /// <summary>One answer for both views: a take of the score or of the roll runs.</summary>
    private bool IsTakeRunning => TakeRules.IsRunning(scoreTake.IsRecording, PianoRoll.IsRecording);

    /// <summary>Record was chosen again while the score's take runs: the song stops and the take is written.</summary>
    public void EndScoreTake()
    {
        StopAllSound();
        FinishScoreTake("");
    }

    private void StartScoreTake()
    {
        string noKeyboard = MidiInputHub.WhyNoKeyboard();
        if (noKeyboard.Length > 0)
        {
            ShowMessage(noKeyboard);
            return;
        }

        if (WaitsForSounds(ToggleScoreRecording))
        {
            return;
        }

        var (play, problem) = PlayForRecording();
        if (play is null || screen is null)
        {
            ShowMessage(problem);
            return;
        }

        // The host answered with the song time heard just now; the device clock is read at once, so the two belong together.
        double clockNow = MidiInputHub.NowMilliseconds;
        var settings = MidiInputHub.Settings;

        // The grid of the take is the length box: a note is rounded to the step of the length a typed note would get.
        var target = MidiKeyEntry.TargetFor(screen);
        KeptTake.Clear();
        scoreTake.Start(
            RollTempoMap.From(screen.Score, RollTimeMap.From(screen.Score)), play.StartTick, play.StartMilliseconds, play.HeardMilliseconds, clockNow, play.SpeedPercent,
            target, settings.RecordOffsetMilliseconds, settings.RecordTidying, play.PlayOrder, play.PlaceBeforeSleep);
        // The notes are written where the cursor is, so the rest it is in opens as without playing.
        screen.KeepsRestsClosed = false;
        PianoRoll.ShowTakeState();
        midiKeys.Reset();
        isHeldChordShown = false;
        string warning = RollKeptTake.StartWarning(screen.Score, target, play.StartTick);
        ShowNotice(warning.Length == 0 ? RecordingStatus : $"{RecordingStatus} {warning}");
    }

    /// <summary>The song stopped (the person, the end of the song, or an edit): the take ends with it (FR-N27).</summary>
    private void ScorePlaybackStopped(string reason = "") => FinishScoreTake(reason);

    /// <summary>Playing started again from another place, or the speed changed: the take no longer matches the music, so it ends and keeps what was played.</summary>
    private void ScorePlaybackRestarted() => FinishScoreTake(TakeRestartedSentence);

    /// <summary>Ends the take now and writes it a moment later, outside whatever edit or stop is running (writing is an edit of the song, and must not start inside another).</summary>
    private void FinishScoreTake(string reason)
    {
        if (!scoreTake.IsRecording)
        {
            return;
        }

        var result = scoreTake.Stop(MidiInputHub.NowMilliseconds, reason);
        PianoRoll.ShowTakeState();
        var recordedScreen = screen;
        playTimer.Dispatcher.BeginInvoke(() => WriteScoreTake(result, recordedScreen));
    }

    /// <summary>The song is about to be left: a running take ends and is written at once, so the question about unsaved changes that comes next counts it.</summary>
    private void FinishScoreTakeNow()
    {
        if (!scoreTake.IsRecording)
        {
            return;
        }

        var result = scoreTake.Stop(MidiInputHub.NowMilliseconds, "");
        PianoRoll.ShowTakeState();
        StopAllSound();
        WriteScoreTake(result, screen);
    }

    private void WriteScoreTake(RollRecordingResult result, EditorScreen? recordedScreen)
    {
        if (result.Command is null)
        {
            ShowMessage(result.Message);
            return;
        }

        if (screen is null)
        {
            ShowMessage(TakeClosedSongSentence);
            return;
        }

        if (!ReferenceEquals(screen, recordedScreen))
        {
            ShowMessage(TakeOtherSongSentence);
            return;
        }

        var (command, problem) = result.CommandIn(screen.Score);
        if (command is null)
        {
            ShowMessage(problem);
            KeepRefusedTake(result, screen.Score);
            return;
        }

        if (!ApplyRollTake(command))
        {
            KeepRefusedTake(result, screen.Score);
            return;
        }

        ShowNotice(string.Join(" ", new[] { result.Message, command.Summary }.Where(text => text.Length > 0)));
    }
}
