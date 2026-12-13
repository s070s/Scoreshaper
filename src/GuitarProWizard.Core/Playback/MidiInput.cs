namespace GuitarProWizard.Core.Playback;

public enum MidiInputKind { NoteOn, NoteOff, Sustain }

/// <summary>
/// One thing played on a MIDI keyboard. <see cref="Key"/> and <see cref="Velocity"/> (1 to 127; 0 for a note-off or a pedal) are as played;
/// <see cref="IsSustainDown"/> is the pedal for <see cref="MidiInputKind.Sustain"/>. <see cref="Milliseconds"/> is the time the app got it, from one clock
/// shared by every device (so a take can order the events of two keyboards).
/// </summary>
public readonly record struct MidiInputEvent(MidiInputKind Kind, int Channel, int Key, int Velocity, bool IsSustainDown, string DeviceName, double Milliseconds)
{
    public const int HighestKey = 127;
    public const int LowestNoteOnVelocity = 1;
    public const int HighestVelocity = 127;

    /// <summary>A key goes down on channel 0; the velocity is as played, 1 to 127 (FR-N25). For tests and code that makes events itself; the device code uses <see cref="MidiInputMessage"/>.</summary>
    public static MidiInputEvent NoteOn(int key, int velocity, double milliseconds, string deviceName = "")
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(velocity, LowestNoteOnVelocity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(velocity, HighestVelocity);
        return new MidiInputEvent(MidiInputKind.NoteOn, 0, CheckedKey(key), velocity, false, deviceName, milliseconds);
    }

    /// <summary>A key goes up on channel 0.</summary>
    public static MidiInputEvent NoteOff(int key, double milliseconds, string deviceName = "") =>
        new(MidiInputKind.NoteOff, 0, CheckedKey(key), 0, false, deviceName, milliseconds);

    /// <summary>The sustain pedal goes down.</summary>
    public static MidiInputEvent SustainOn(double milliseconds, string deviceName = "") =>
        new(MidiInputKind.Sustain, 0, 0, 0, true, deviceName, milliseconds);

    /// <summary>The sustain pedal comes up.</summary>
    public static MidiInputEvent SustainOff(double milliseconds, string deviceName = "") =>
        new(MidiInputKind.Sustain, 0, 0, 0, false, deviceName, milliseconds);

    private static int CheckedKey(int key)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(key);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key, HighestKey);
        return key;
    }
}

/// <summary>
/// Where MIDI keyboard events come from: Windows' MIDI input in the app, a list fed by hand in the tests. <see cref="Received"/> is raised on the thread
/// of the device driver, not the window's thread: a handler must be quick and must not touch the window (queue the event instead).
/// </summary>
public interface IMidiInputSource
{
    event Action<MidiInputEvent>? Received;
}

/// <summary>Reads the three bytes of a MIDI short message (the form Windows hands to the input callback) into a <see cref="MidiInputEvent"/>.</summary>
public static class MidiInputMessage
{
    private const int NoteOffStatus = 0x80;
    private const int NoteOnStatus = 0x90;
    private const int ControllerStatus = 0xB0;
    private const int SustainController = 64;
    private const int SustainDownFrom = 64;
    private const int StatusKindMask = 0xF0;
    private const int ChannelMask = 0x0F;
    private const int ByteMask = 0xFF;
    private const int DataMask = 0x7F;

    /// <summary>The event of the packed message (status, then data 1, then data 2, one byte each); null for a message the app does not use (pitch wheel, program change, clock).</summary>
    public static MidiInputEvent? Decode(int packedMessage, string deviceName, double milliseconds)
    {
        int status = packedMessage & ByteMask;
        int first = (packedMessage >> 8) & DataMask;
        int second = (packedMessage >> 16) & DataMask;
        int channel = status & ChannelMask;
        switch (status & StatusKindMask)
        {
            case NoteOnStatus when second > 0:
                return new MidiInputEvent(MidiInputKind.NoteOn, channel, first, second, false, deviceName, milliseconds);
            case NoteOnStatus:
            case NoteOffStatus:
                // A note-on with velocity 0 is a note-off, as the MIDI standard says.
                return new MidiInputEvent(MidiInputKind.NoteOff, channel, first, 0, false, deviceName, milliseconds);
            case ControllerStatus when first == SustainController:
                return new MidiInputEvent(MidiInputKind.Sustain, channel, 0, 0, second >= SustainDownFrom, deviceName, milliseconds);
            default:
                return null;
        }
    }
}
