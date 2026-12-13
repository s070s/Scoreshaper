namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a MIDI keyboard did (FR-N04): a key went down or up, or the sustain pedal went down or up.</summary>
public enum MidiInputKind
{
    NoteOn,
    NoteOff,
    SustainOn,
    SustainOff,
}

/// <summary>
/// One thing a MIDI keyboard did, with the time it arrived. <see cref="Milliseconds"/> comes from a monotonic clock the caller supplies (the device code in the
/// app, exact numbers in a test), so a take is the same in a test and in the app (BR-GH24). A key released with velocity 0 is the device code's job to turn
/// into <see cref="MidiInputKind.NoteOff"/>. Pitch and velocity are 0 for a pedal event.
/// </summary>
public readonly record struct MidiInputEvent(MidiInputKind Kind, int Pitch, int Velocity, string DeviceName, double Milliseconds)
{
    public const int HighestPitch = 127;
    public const int LowestNoteOnVelocity = 1;
    public const int HighestVelocity = 127;

    /// <summary>A key goes down; the velocity is as played, 1 to 127 (FR-N25).</summary>
    public static MidiInputEvent NoteOn(int pitch, int velocity, double milliseconds, string deviceName = "") =>
        new(MidiInputKind.NoteOn, CheckedPitch(pitch), CheckedVelocity(velocity), deviceName, milliseconds);

    /// <summary>A key goes up.</summary>
    public static MidiInputEvent NoteOff(int pitch, double milliseconds, string deviceName = "") =>
        new(MidiInputKind.NoteOff, CheckedPitch(pitch), 0, deviceName, milliseconds);

    /// <summary>The sustain pedal goes down.</summary>
    public static MidiInputEvent SustainOn(double milliseconds, string deviceName = "") =>
        new(MidiInputKind.SustainOn, 0, 0, deviceName, milliseconds);

    /// <summary>The sustain pedal comes up.</summary>
    public static MidiInputEvent SustainOff(double milliseconds, string deviceName = "") =>
        new(MidiInputKind.SustainOff, 0, 0, deviceName, milliseconds);

    private static int CheckedPitch(int pitch)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pitch);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pitch, HighestPitch);
        return pitch;
    }

    private static int CheckedVelocity(int velocity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(velocity, LowestNoteOnVelocity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(velocity, HighestVelocity);
        return velocity;
    }
}
