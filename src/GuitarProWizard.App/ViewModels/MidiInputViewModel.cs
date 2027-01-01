using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The MIDI input page of All settings (BR-GH28): the connected MIDI keyboards, each on or off, remembered by name (BR-GH29). It is not part of
/// SettingsViewModel, so a keyboard coming or going never marks the preset as changed; it saves the settings itself when the person turns a keyboard on or off.
/// </summary>
public sealed partial class MidiInputViewModel : ObservableObject
{
    private readonly Action saveSettings;
    private readonly Action saveQuickly;

    private readonly Func<MidiInputSettings> settingsOf;
    private readonly MidiPageLine pageLine = new();

    /// <param name="saveQuickly">The save for the Timing offset slider, which changes many times in a row.</param>
    public MidiInputViewModel(Func<MidiInputSettings> settingsOf, Action saveSettings, Action saveQuickly)
    {
        this.saveQuickly = saveQuickly;
        this.settingsOf = settingsOf;
        this.saveSettings = saveSettings;
        MidiInputHub.DevicesChanged += ShowDevices;
        MidiInputHub.Notice += ShowNotice;
        ShowDevices();
    }

    /// <summary>Starts looking for keyboards. Called once the window is on screen, because Windows is slow to list them the first time.</summary>
    public void StartLooking() => MidiInputHub.Start(settingsOf);

    /// <summary>The keyboards Windows lists now; empty with none connected.</summary>
    public ObservableCollection<MidiDeviceRow> Devices { get; } = [];

    /// <summary>The sentence of the page when no keyboard is connected ("" otherwise).</summary>
    public string EmptyText => MidiInputHub.EmptyText;

    /// <summary>The last thing that happened to a keyboard (found, unplugged), in plain words; "" before anything did.</summary>
    [ObservableProperty]
    private string notice = "";

    public int LowestRecordOffset => RollTakeRecorder.LowestOffsetMilliseconds;

    public int HighestRecordOffset => RollTakeRecorder.HighestOffsetMilliseconds;

    /// <summary>Record timing offset (FR-N09), in milliseconds, kept between the limits; remembered at once.</summary>
    public int RecordOffsetMilliseconds
    {
        get => RollTakeRecorder.ClampOffset(settingsOf().RecordOffsetMilliseconds);
        set
        {
            int offset = RollTakeRecorder.ClampOffset(value);
            if (offset == settingsOf().RecordOffsetMilliseconds)
            {
                return;
            }

            settingsOf().RecordOffsetMilliseconds = offset;
            saveQuickly();
            OnPropertyChanged();
        }
    }

    /// <summary>Takes cleaned up (FR-N26) as the index of the segmented switch: 0 Off, 1 Light.</summary>
    public int RecordTidyingIndex
    {
        get => settingsOf().RecordTidying == RollTidying.Off ? 0 : 1;
        set
        {
            var tidying = value == 0 ? RollTidying.Off : RollTidying.Light;
            if (tidying == settingsOf().RecordTidying)
            {
                return;
            }

            settingsOf().RecordTidying = tidying;
            saveSettings();
            OnPropertyChanged();
        }
    }

    /// <summary>The page shows the saved offset and tidying again (they were put back from outside the page).</summary>
    public void ShowChoice()
    {
        OnPropertyChanged(nameof(RecordOffsetMilliseconds));
        OnPropertyChanged(nameof(RecordTidyingIndex));
    }

    /// <summary>The MIDI input page came on screen: looks for keyboards again at once, so one plugged in a moment ago is listed.</summary>
    public void LookAgain() => MidiInputHub.Rescan();

    private void ShowNotice(MidiNotice news)
    {
        pageLine.Tell(news);
        Notice = pageLine.For(MidiInputHub.Devices);
    }

    private void ShowDevices()
    {
        var devices = MidiInputHub.Devices;
        Notice = pageLine.For(devices);
        bool isSameList = devices.Select(device => device.Name).SequenceEqual(Devices.Select(row => row.Name));
        if (isSameList)
        {
            // Only a state or a sentence changed: the rows read it again, none is replaced (a switch being clicked stays where it is).
            Devices.ToList().ForEach(row => row.Refresh());
            return;
        }

        Devices.Clear();
        foreach (var device in devices)
        {
            Devices.Add(new MidiDeviceRow(device, ChangeDevice));
        }

        OnPropertyChanged(nameof(EmptyText));
    }

    private void ChangeDevice(string name, bool isOn)
    {
        MidiInputHub.SetDeviceOn(name, isOn);
        saveSettings();
    }
}

/// <summary>One keyboard of the MIDI input page: its name, a switch and a line saying whether it is ready or why not.</summary>
public sealed class MidiDeviceRow(MidiInputDevice device, Action<string, bool> changed) : ObservableObject
{
    public string Name => device.Name;

    public string Status => device.StatusText;

    public bool IsOn
    {
        get => device.IsOn;
        set => changed(device.Name, value);
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(IsOn));
    }

    /// <summary>The row's name for a screen reader: the keyboard's name, not the class name.</summary>
    public override string ToString() => Name;
}
