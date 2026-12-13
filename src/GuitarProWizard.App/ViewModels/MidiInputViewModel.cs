using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.App.Sound;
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

    public MidiInputViewModel(Func<MidiInputSettings> settingsOf, Action saveSettings)
    {
        this.saveSettings = saveSettings;
        MidiInputHub.Start(settingsOf);
        MidiInputHub.DevicesChanged += ShowDevices;
        MidiInputHub.Notice += sentence => Notice = sentence;
        ShowDevices();
    }

    /// <summary>The keyboards Windows lists now; empty with none connected.</summary>
    public ObservableCollection<MidiDeviceRow> Devices { get; } = [];

    /// <summary>The sentence of the page when no keyboard is connected ("" otherwise).</summary>
    public string EmptyText => MidiInputHub.EmptyText;

    /// <summary>The last thing that happened to a keyboard (found, unplugged), in plain words; "" before anything did.</summary>
    [ObservableProperty]
    private string notice = "";

    /// <summary>The MIDI input page came on screen: looks for keyboards again at once, so one plugged in a moment ago is listed.</summary>
    public void LookAgain() => MidiInputHub.Rescan();

    private void ShowDevices()
    {
        var devices = MidiInputHub.Devices;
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
}
