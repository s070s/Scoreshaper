namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Which MIDI keyboards are used (page MIDI input of All settings), remembered by the name Windows gives the device (BR-GH29). A name in neither list
/// is a keyboard never seen before. It belongs to the person, not to a preset, so choosing a preset keeps it. Old settings files load two empty lists.
/// </summary>
public sealed class MidiInputSettings
{
    /// <summary>Devices the person has on (or that were found at the start and so were on by default).</summary>
    public List<string> OnDevices { get; set; } = [];

    /// <summary>Devices the person turned off.</summary>
    public List<string> OffDevices { get; set; } = [];
}
