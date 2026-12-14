using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The computer keyboard as a piano (FR-N01, N02, N29, N30), without any window: two rows of letter keys make two octaves, Minus and Equals shift the octave,
/// and keys that are held together make a chord. The window passes each key down and key up with the key's own name (<see cref="EditorKeys.Normalize"/> is
/// applied here); a key follows the Windows layout because WPF names the key by its letter (FR-N01 default "Follow the Windows keyboard layout").
/// </summary>
public sealed class RollComputerKeyboard
{
    /// <summary>The octave the keyboard starts at: C3 (FR-N01), with C4 = MIDI 60 as everywhere in ScoreShaper.</summary>
    public const int DefaultOctave = 3;

    public const int LowestOctave = -1;
    public const int HighestOctave = 7;

    /// <summary>The loudness of a note from the computer keyboard (FR-N29).</summary>
    public const int DefaultVelocity = 100;

    public const int KeyCount = 24;

    // The lower row is the first octave (Z is C, S is C sharp, X is D, ...), the row of Q is the second octave one above, with the number keys as the black keys.
    private const string LowerOctaveKeys = "ZSXDCVGBHNJM";
    private const string UpperOctaveKeys = "Q2W3ER5T6Y7U";

    private static readonly Dictionary<string, int> SemitoneOfKey = BuildKeyMap();

    private readonly Dictionary<string, int> heldPitches = [];
    private readonly List<int> chord = [];

    public int Octave { get; private set; } = DefaultOctave;

    public int Velocity { get; private set; } = DefaultVelocity;

    /// <summary>True while at least one piano key is held down.</summary>
    public bool HasHeldKeys => heldPitches.Count > 0;

    /// <summary>The pitches of the keys held down now (for the chord name of FR-N28).</summary>
    public IEnumerable<int> HeldPitches => heldPitches.Values;

    /// <summary>The letter and number keys that play a note, in pitch order from the lowest.</summary>
    public static IReadOnlyList<string> PianoKeys { get; } = [.. LowerOctaveKeys.Select(letter => letter.ToString()), .. UpperOctaveKeys.Select(letter => letter.ToString())];

    /// <summary>The lowest pitch of the keyboard now: the C of the octave.</summary>
    public int LowestPitch => (Octave + 1) * MusicLimits.SemitonesPerOctave;

    /// <summary>True when the key (WPF's name of it: "Z", "D2") is one of the two octaves of the piano.</summary>
    public static bool IsPianoKey(string keyName) => SemitoneOfKey.ContainsKey(EditorKeys.Normalize(keyName));

    /// <summary>The pitch a key plays in the given octave, or null when the key is not a piano key or the pitch is outside MIDI.</summary>
    public static int? PitchOf(string keyName, int octave)
    {
        if (!SemitoneOfKey.TryGetValue(EditorKeys.Normalize(keyName), out int semitone))
        {
            return null;
        }

        int pitch = (octave + 1) * MusicLimits.SemitonesPerOctave + semitone;
        return pitch is >= 0 and <= RollViewport.MaxPitch ? pitch : null;
    }

    /// <summary>Minus (direction -1) or Equals (1): the octave moves by one, kept so every key still plays a MIDI pitch. False when it cannot move any further.</summary>
    public bool ShiftOctave(int direction)
    {
        int moved = Math.Clamp(Octave + Math.Sign(direction), LowestOctave, HighestOctave);
        if (moved == Octave)
        {
            return false;
        }

        Octave = moved;
        return true;
    }

    /// <summary>Sets the velocity of the notes, cut to the MIDI range 1 to 127 (FR-N29).</summary>
    public void SetVelocity(int velocity) => Velocity = Math.Clamp(velocity, NotePerformance.MinVelocity, NotePerformance.MaxVelocity);

    /// <summary>
    /// A key went down. Returns the pitch to play, or null when the key is no piano key or is already held (the repeat of a held key plays nothing again).
    /// A key that goes down while another is held joins the same chord (FR-N30).
    /// </summary>
    public int? KeyDown(string keyName)
    {
        string key = EditorKeys.Normalize(keyName);
        if (heldPitches.ContainsKey(key) || PitchOf(key, Octave) is not { } pitch)
        {
            return null;
        }

        heldPitches[key] = pitch;
        if (!chord.Contains(pitch))
        {
            chord.Add(pitch);
        }

        return pitch;
    }

    /// <summary>The pitch the held key plays, or null when it is not held (read before <see cref="KeyUp"/>, which forgets it).</summary>
    public int? HeldPitchOf(string keyName) => heldPitches.TryGetValue(EditorKeys.Normalize(keyName), out int pitch) ? pitch : null;

    /// <summary>
    /// A key went up. When it was the last held key, returns the pitches of the whole chord, lowest first (a single note is a chord of one), else null:
    /// the chord is finished only when every key is up. The pitch is the one the key had when it went down, even if the octave moved meanwhile.
    /// </summary>
    public IReadOnlyList<int>? KeyUp(string keyName)
    {
        if (!heldPitches.Remove(EditorKeys.Normalize(keyName)) || heldPitches.Count > 0)
        {
            return null;
        }

        var finished = chord.Order().ToList();
        chord.Clear();
        return finished;
    }

    /// <summary>The keyboard left the roll (another window, another control): the held keys are forgotten, so no key stays down and no half chord is entered.</summary>
    public void ReleaseAll()
    {
        heldPitches.Clear();
        chord.Clear();
    }

    private static Dictionary<string, int> BuildKeyMap()
    {
        var map = new Dictionary<string, int>();
        for (int index = 0; index < LowerOctaveKeys.Length; index++)
        {
            map[LowerOctaveKeys[index].ToString()] = index;
            map[UpperOctaveKeys[index].ToString()] = index + MusicLimits.SemitonesPerOctave;
        }

        return map;
    }
}
