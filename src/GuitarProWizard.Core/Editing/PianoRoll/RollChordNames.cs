using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The name of the chord a set of notes plays (FR-I12, FR-I13): the Chord Builder's chord types and name writing (<see cref="ChordLabel"/>),
/// found by the notes' pitch classes. The lowest note is the root when it can be, else the name is a slash chord ("C/E").
/// A key signature with flats spells the names with flats (D-spell).
/// </summary>
public static class RollChordNames
{
    /// <summary>The chord name of the pitches, or "" when they are fewer than two notes or no known chord. <paramref name="keySignature"/> is the key's sharps (+) or flats (-).</summary>
    public static string NameOf(IEnumerable<int> pitches, int keySignature = 0)
    {
        var list = pitches.ToList();
        var classes = list.Select(pitch => KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave)).Distinct().ToList();
        if (classes.Count < 2)
        {
            return "";
        }

        int bass = KeyNames.Modulo(list.Min(), MusicLimits.SemitonesPerOctave);
        int notesMask = classes.Aggregate(0, (mask, pitchClass) => mask | (1 << pitchClass));
        var roots = new[] { bass }.Concat(classes.Where(pitchClass => pitchClass != bass));
        foreach (int root in roots)
        {
            var type = RollChordStamp.NameableTypes.FirstOrDefault(candidate => MaskOf(candidate, root) == notesMask);
            if (type is not null)
            {
                var spec = new ChordSpec(root, type) { Bass = bass == root ? null : bass };
                return ChordLabel.Name(spec, keySignature < 0);
            }
        }

        return "";
    }

    /// <summary>The name of the chord sounding at the tick, from the edited voice's notes (FR-I12: the play line or the mouse position).</summary>
    public static string NameAt(RollModel model, long tick, int keySignature = 0) =>
        NameOf(model.NotesIn(tick, tick + 1, 0, int.MaxValue).Where(note => !note.IsFaint).Select(note => note.Pitch), keySignature);

    /// <summary>The name of the chord the selected notes play (FR-I13).</summary>
    public static string NameOfSelection(RollModel model, IEnumerable<SelectedItem> selection, int keySignature = 0) =>
        NameOf(selection.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Select(note => note.Pitch), keySignature);

    /// <summary>The pitch classes of the chord type on the root, as a bit set.</summary>
    private static int MaskOf(ChordQuality type, int root) =>
        type.Offsets.Aggregate(0, (mask, offset) => mask | (1 << KeyNames.Modulo(root + offset, MusicLimits.SemitonesPerOctave)));
}
