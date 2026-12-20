using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the Tuner shows for one pitch: the note, how far from it (-50 to +50 cents, the needle's place) and whether it is in tune (within 5 cents).</summary>
public sealed record TunerReading(string Note, double Cents, bool IsInTune);

/// <summary>One string of the track the Tuner was opened for: its note name and sounding pitch (MIDI number).</summary>
public sealed record TunerString(string Name, int Pitch);

/// <summary>
/// The logic of the Tuner window (Tools, Strings and tuning): the strings of the track under the cursor (lowest first, from its tuning, with no capo), the note and cents of a pitch found by
/// <see cref="Audio.TunerPitch"/> against the nearest string (or against the nearest note in Free tuning), and the short sound of a string at A4 = 440 Hz. The window only shows this.
/// </summary>
public sealed class TunerState
{
    /// <summary>The pitch of A4; fixed.</summary>
    public const double ReferenceHertz = 440;

    /// <summary>A pitch within this many cents of its note shows green.</summary>
    public const double InTuneCents = 5;

    /// <summary>The needle's end on each side, in cents (half a semitone: farther off is the next note).</summary>
    public const double NeedleCents = 50;

    private const int ReferenceNote = 69;
    private const int ReferenceNoteTicks = 1920;

    private readonly Track? track;

    public TunerState(Track? track)
    {
        this.track = track;
        var staff = track?.Staves[0];
        Strings = staff is { IsStringed: true, Tuning.Count: > 0 }
            ? [.. staff.Tuning.Select(pitch => (int)pitch).Reverse().Select(pitch => new TunerString(NoteNames.ToName(pitch), pitch))]
            : [];
        IsFree = Strings.Count == 0;
    }

    /// <summary>The strings of the track, the lowest first; none for a track without strings (the Tuner is then in Free tuning).</summary>
    public IReadOnlyList<TunerString> Strings { get; }

    /// <summary>True in Free tuning: any note is tuned to, not only the strings.</summary>
    public bool IsFree { get; set; }

    /// <summary>The note and cents of a pitch in hertz: against the nearest string, or against the nearest note in Free tuning.</summary>
    public TunerReading Read(double hertz)
    {
        double notes = ReferenceNote + (12 * Math.Log2(hertz / ReferenceHertz));
        double target = IsFree || Strings.Count == 0 ? Math.Round(notes) : Strings.MinBy(tuned => Math.Abs(notes - tuned.Pitch))!.Pitch;
        double cents = Math.Clamp((notes - target) * 100, -NeedleCents, NeedleCents);
        return new TunerReading(NoteNames.ToName((int)target), cents, Math.Abs(cents) <= InTuneCents);
    }

    /// <summary>The pitch of a MIDI note at A4 = 440 Hz.</summary>
    public static double HertzOf(int pitch) => ReferenceHertz * Math.Pow(2, (pitch - ReferenceNote) / 12.0);

    /// <summary>The short MIDI of one string's note with the sound of the track; null when there is no such string or its pitch is no MIDI key.</summary>
    public byte[]? ReferenceMidi(TunerString tuned) =>
        track is null ? null : EditorPlayback.PreviewRunMidi(track, [tuned.Pitch], ReferenceNoteTicks, ReferenceNoteTicks);
}

/// <summary>The Tuner tool: its id and group, and the window's state for the track under the cursor.</summary>
public static class TunerTool
{
    /// <summary>The id of the tool; the runner shows the window for it instead of a settings dialog.</summary>
    public const string Id = "tuner";

    public const string Group = TuningTool.Group;

    /// <summary>The window's state for the track under the cursor.</summary>
    public static TunerState Open(EditorScreen screen) => new(screen.Score.Tracks[screen.Cursor.Track]);
}
