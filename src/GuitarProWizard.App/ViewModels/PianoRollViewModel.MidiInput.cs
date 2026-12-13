using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The MIDI keyboard in the roll (FR-N04, FR-N15, FR-N17): the input light that names the keyboard playing, and the active track's sound given to the
/// keyboard, so its notes sound through the Windows synth with that instrument, also while a song plays. The devices, their list and the live sound are
/// <see cref="MidiInputHub"/>; recording and step entry are separate parts. Nothing here edits notes.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const int LightMilliseconds = 250;
    private const int DrumChannel = 9;
    private const string NoKeyboardTip = "MIDI input: no keyboard is on. Plug one in and switch it on in Settings, MIDI input.";

    private readonly DispatcherTimer lightTimer = new() { Interval = TimeSpan.FromMilliseconds(LightMilliseconds) };

    /// <summary>True for a moment after MIDI arrived: the input light is lit.</summary>
    [ObservableProperty]
    private bool isMidiLit;

    /// <summary>What the input light says: which keyboard just played, else which keyboards are on.</summary>
    [ObservableProperty]
    private string midiLightToolTip = NoKeyboardTip;

    private void StartMidiInput()
    {
        lightTimer.Tick += (_, _) => DimMidiLight();
        MidiInputHub.Activity += LightMidi;
        MidiInputHub.DevicesChanged += ShowIdleMidiTip;
        MidiInputHub.Notice += host.ShowMessage;
        ShowIdleMidiTip();
    }

    private void StopMidiInput()
    {
        lightTimer.Stop();
        MidiInputHub.Activity -= LightMidi;
        MidiInputHub.DevicesChanged -= ShowIdleMidiTip;
        MidiInputHub.Notice -= host.ShowMessage;
        MidiInputHub.SetVoice(null);
    }

    /// <summary>Gives the keyboard the sound of the roll's track (the drum kit on channel 10 for a drum track); no sound without a shown roll and track (BR-GH7).</summary>
    private void PublishLiveVoice()
    {
        if (!isShown || Model is null || screen is null || ModelTrack < 0 || ModelTrack >= screen.Score.Tracks.Count)
        {
            MidiInputHub.SetVoice(null);
            return;
        }

        var playback = screen.Score.Tracks[ModelTrack].PlaybackInfo;
        int channel = IsDrumTrack ? DrumChannel : (int)playback.PrimaryChannel;
        MidiInputHub.SetVoice(new LiveVoice(channel, (int)playback.Program, IsDrumTrack));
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
        MidiLightToolTip = names.Length == 0 ? NoKeyboardTip : $"MIDI input ready: {string.Join(", ", names)}";
    }
}
