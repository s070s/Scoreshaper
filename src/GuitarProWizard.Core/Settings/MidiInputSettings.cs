using GuitarProWizard.Core.Editing.PianoRoll;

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

    /// <summary>FR-N09 "Record timing offset": milliseconds a recorded take is moved later (negative: earlier), to make up for latency; -150 to 150, 0 by default.</summary>
    public int RecordOffsetMilliseconds { get; set; }

    /// <summary>FR-N26 "Recorded takes cleaned up": how much the exact timing of a take is tidied; Light by default.</summary>
    public RollTidying RecordTidying { get; set; } = RollTidying.Light;
}
