using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Settings;

/// <summary>Reset all settings for the MIDI keyboards: the new settings know none of them, so each listed one is on again, as at a first start.</summary>
public static class MidiKeyboardsReset
{
    public static void AllOnAgain(MidiInputDeviceList list)
    {
        foreach (string name in list.Devices.Select(device => device.Name).ToList())
        {
            // Off and on again: a keyboard that is on already would not be remembered by switching it on alone.
            list.SetOn(name, false);
            list.SetOn(name, true);
        }
    }
}
