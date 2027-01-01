using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The MIDI keyboard in the roll (FR-N04, FR-N15, FR-N17): the input light that names the keyboard playing, and the active track's sound given to the
/// keyboard, so its notes sound through the app's sound (SoundDevice) with that instrument, also while a song plays. The devices, their list and the live sound are
/// <see cref="MidiInputHub"/>. Step entry from the keyboard (FR-N05) and the name of the held chord (FR-N28) are here too; the rules are in
/// <see cref="RollMidiStepEntry"/> and <see cref="RollHeldKeys"/>. Recording is <see cref="RollRecordingSession"/> and the Recording part.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const int LightMilliseconds = 250;
    private const int DrumChannel = 9;
    private const string NoKeyboardTip = $"MIDI input: {MidiInputDeviceList.NoKeyboardSentence}";

    private readonly DispatcherTimer lightTimer = new() { Interval = TimeSpan.FromMilliseconds(LightMilliseconds) };

    // Ticks when the chord window of the first key has closed, so a single note is entered without waiting for another key.
    private readonly DispatcherTimer chordTimer = new() { Interval = TimeSpan.FromMilliseconds(RollMidiStepEntry.ChordWindowMilliseconds) };
    private readonly RollMidiStepEntry midiEntry = new();
    private bool isHeldChordShown;

    /// <summary>True for a moment after MIDI arrived: the input light is lit.</summary>
    [ObservableProperty]
    private bool isMidiLit;

    /// <summary>What the input light says: which keyboard just played, else which keyboards are on.</summary>
    [ObservableProperty]
    private string midiLightToolTip = NoKeyboardTip;

    private void StartMidiInput()
    {
        lightTimer.Tick += (_, _) => DimMidiLight();
        chordTimer.Tick += (_, _) => EnterOpenMidiChord();
        MidiInputHub.EventReceived += QueueMidiEvent;
        MidiInputHub.Activity += LightMidi;
        MidiInputHub.DevicesChanged += ShowIdleMidiTip;
        MidiInputHub.Notice += ShowMidiNotice;
        MidiInputHub.DeviceLost += OnMidiDeviceLost;
        MidiInputHub.KeysLetGo += ForgetHeldMidiKeys;
        ShowIdleMidiTip();
    }

    private void StopMidiInput()
    {
        lightTimer.Stop();
        chordTimer.Stop();
        MidiInputHub.EventReceived -= QueueMidiEvent;
        MidiInputHub.Activity -= LightMidi;
        MidiInputHub.DevicesChanged -= ShowIdleMidiTip;
        MidiInputHub.Notice -= ShowMidiNotice;
        MidiInputHub.DeviceLost -= OnMidiDeviceLost;
        MidiInputHub.KeysLetGo -= ForgetHeldMidiKeys;
        MidiInputHub.SetVoice(null);
    }

    // A problem shows as one; good news takes the line only when it writes over nothing else.
    private void ShowMidiNotice(MidiNotice notice)
    {
        if (notice.IsProblem)
        {
            host.ShowMessage(notice.Text);
        }
        else if (notice.IsWrittenOver(host.ShownMessage))
        {
            host.ShowNotice(notice.Text);
        }
    }

    /// <summary>
    /// Gives the keyboard the sound of the roll's track (the drum kit on channel 10 for a drum track); no sound without a shown roll and track (BR-GH7).
    /// While the roll is hidden the Editor gives the keyboard the sound of the score's track, so this leaves it alone.
    /// </summary>
    public void PublishLiveVoice()
    {
        if (!isShown)
        {
            return;
        }

        if (Model is null || screen is null || ModelTrack < 0 || ModelTrack >= screen.Score.Tracks.Count)
        {
            MidiInputHub.SetVoice(null);
            return;
        }

        var track = screen.Score.Tracks[ModelTrack];
        var playback = track.PlaybackInfo;
        int channel = IsDrumTrack ? DrumChannel : (int)playback.PrimaryChannel;
        var sound = SoundInForce.At(track, CursorTick());
        MidiInputHub.SetVoice(new LiveVoice(
            channel, sound.Program, IsDrumTrack, RollDrumRows.EdgeKeysOf(track.Staves[0]), sound.Levels.ChannelVolume, sound.Levels.ChannelPan));
    }

    private void LightMidi(string deviceName)
    {
        IsMidiLit = true;
        MidiLightToolTip = $"MIDI input: playing from {deviceName}";
        lightTimer.Stop();
        lightTimer.Start();
    }

    private void DimMidiLight()
    {
        lightTimer.Stop();
        IsMidiLit = false;
        ShowIdleMidiTip();
    }

    private void ShowIdleMidiTip()
    {
        if (IsMidiLit)
        {
            return;
        }

        string[] names = [.. MidiInputHub.Devices.Where(device => device.IsOn && device.Problem.Length == 0).Select(device => device.Name)];
        MidiLightToolTip = names.Length == 0 ? $"MIDI input: {MidiInputDeviceList.WhyNoKeyboard(MidiInputHub.Devices)}" : $"MIDI input ready: {string.Join(", ", names)}";
    }

    // ----- Step entry and the held chord (FR-N05, FR-N28) -----

    // Runs on a Windows thread: the event goes to the window's thread in the order it came, where the roll is used.
    private void QueueMidiEvent(MidiInputEvent played) => lightTimer.Dispatcher.BeginInvoke(() => HandleMidiEvent(played));

    private void HandleMidiEvent(MidiInputEvent played)
    {
        // A take hears every key, also when the roll was switched away from meanwhile.
        recording.Feed(played);
        if (!isShown || Model is null || screen is null)
        {
            ForgetHeldMidiKeys();
            return;
        }

        // The same switch as the computer keyboard's entering (BR-GH9: the same step length too).
        bool entersNotes = TakeRules.EntersPlayedKeys(host.IsPageShown, host.IsWindowInFront, IsTakeRunning);
        if (!entersNotes && !IsTakeRunning)
        {
            midiEntry.Reset();
            chordTimer.Stop();
            return;
        }

        midiEntry.IsOn = EntersKeyboardNotes && entersNotes;
        if (!midiEntry.IsOn)
        {
            // Forgets an open chord; the held keys are still tracked for the chord's name.
            midiEntry.Flush();
        }

        midiEntry.IsDrumTrack = IsDrumTrack;
        var finished = midiEntry.Accept(played);
        if (finished is not null)
        {
            EnterKeys(finished, RollKeySource.MidiKeyboard);
        }

        if (!midiEntry.HasOpenChord)
        {
            chordTimer.Stop();
        }
        else if (finished is not null || !chordTimer.IsEnabled)
        {
            // A new chord began: its window runs from now.
            chordTimer.Stop();
            chordTimer.Start();
        }

        if (played.Kind != MidiInputKind.Sustain)
        {
            ShowHeldChord();
        }
    }

    /// <summary>A key let go while the roll does not listen, or on a keyboard that went away, would count as held for ever.</summary>
    private void ForgetHeldMidiKeys()
    {
        midiEntry.Reset();
        chordTimer.Stop();
        isHeldChordShown = false;
    }

    private void OnMidiDeviceLost(string sentence)
    {
        ForgetHeldMidiKeys();
        if (Model is not null && screen is not null)
        {
            ShowIdleStatus();
        }
    }

    private void EnterOpenMidiChord()
    {
        chordTimer.Stop();
        if (midiEntry.Flush() is { } chord)
        {
            EnterKeys(chord, RollKeySource.MidiKeyboard);
        }
    }

    /// <summary>What decides whether a letter key is the MIDI keyboard's rest (BR-GH11), a piano key or neither (<see cref="RollLetterKeys"/>).</summary>
    private RollLetterKeySwitches LetterKeySwitches() => new(
        isKeyboardPiano,
        EntersKeyboardNotes && !IsTakeRunning,
        MidiInputHub.Devices.Any(device => device.IsOn && device.Problem.Length == 0));

    /// <summary>A rest: the chord being played is entered first, then the step place moves one step on with no note.</summary>
    private void EnterMidiRest()
    {
        if (Model is null || screen is null)
        {
            return;
        }

        EnterOpenMidiChord();
        long nextTick = RollStepEntry.TickAfterRest(Model!.Time, stepEntry.TickFor(CursorTick()), KeyContext());
        MovePlayTo(nextTick);
        stepEntry.Entered(CursorTick(), nextTick);
        host.SayEnteredNotes([]);
    }

    /// <summary>Shows the name of the chord held on the MIDI or the computer keyboard in the status line; when the keys are let go the usual status returns.</summary>
    private void ShowHeldChord()
    {
        if (Model is null || screen is null)
        {
            return;
        }

        // On a drum track each key is a drum, so the keys make no chord.
        string name = IsDrumTrack ? "" : midiEntry.Held.ChordName(computerKeyboard.HeldPitches, KeySignatureAt(CursorTick()));
        if (name.Length > 0)
        {
            isHeldChordShown = true;
            StatusText = ChordNameStart + name;
            return;
        }

        if (!isHeldChordShown)
        {
            return;
        }

        isHeldChordShown = false;
        isHovering = false;
        ShowIdleStatus();
    }
}
