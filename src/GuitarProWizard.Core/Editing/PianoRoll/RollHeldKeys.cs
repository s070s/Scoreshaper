namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The keys held down on a MIDI keyboard, and the name of the chord they play (FR-N28).</summary>
public sealed class RollHeldKeys
{
    private readonly HashSet<int> pitches = [];

    public int Count => pitches.Count;

    public void Press(int pitch) => pitches.Add(pitch);

    public void Release(int pitch) => pitches.Remove(pitch);

    public void Clear() => pitches.Clear();

    /// <summary>
    /// The chord name of these keys together with <paramref name="otherPitches"/> (the held keys of the computer keyboard), as the status line shows it:
    /// "" when fewer than two different notes are held (one key is no chord) or they are no known chord. <paramref name="keySignature"/> is the key's sharps (+) or flats (-).
    /// </summary>
    public string ChordName(IEnumerable<int> otherPitches, int keySignature = 0) =>
        RollChordNames.NameOf(pitches.Concat(otherPitches), keySignature);
}
