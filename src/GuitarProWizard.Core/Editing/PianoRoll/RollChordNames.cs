using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The name of the chord a set of notes plays (FR-I12, FR-I13): the Chord builder's chord types and name writing (<see cref="ChordLabel"/>),
/// found by the notes' pitch classes. The lowest note is the root when it can be, else the name is a slash chord ("C/E").
/// A key signature with flats spells the names with flats (D-spell).
/// </summary>
public static class RollChordNames
{
    private const int BeatTicks = 960;

    /// <summary>The chord name of the pitches, or "" when they are fewer than two notes or no known chord. <paramref name="keySignature"/> is the key's sharps (+) or flats (-).</summary>
    public static string NameOf(IEnumerable<int> pitches, int keySignature)
    {
        var list = pitches.ToList();
        var classes = list.Select(pitch => KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave)).Distinct().ToList();
        if (classes.Count < 2)
        {
            return "";
        }

        var spec = ChordFit.SpecOf(list, RollChordStamp.NameableTypes);
        return spec is null ? "" : ChordLabel.Name(spec, keySignature < 0);
    }

    /// <summary>The name of the chord sounding at the tick, from the edited voice's notes (FR-I12: the play line or the mouse position).</summary>
    public static string NameAt(RollModel model, long tick, int keySignature) =>
        NameOf(model.NotesIn(tick, tick + 1, 0, int.MaxValue).Where(note => !note.IsFaint).Select(note => note.Pitch), keySignature);

    /// <summary>
    /// The name of the chord written over the tick, for the cursor, which stands on a written place: a strummed or humanized chord sounds beside it.
    /// Grace notes do not count.
    /// </summary>
    public static string NameAtCursor(RollModel model, long tick, int keySignature)
    {
        // A moved note can sound a little outside its written place, so it is looked for a beat to both sides.
        var near = model.NotesIn(tick - BeatTicks, tick + BeatTicks, 0, int.MaxValue);
        var written = near.Where(note => !note.IsFaint && !note.IsGrace && note.WrittenStart <= tick && tick < note.WrittenStart + note.WrittenTicks);
        return NameOf(written.Select(note => note.Pitch), keySignature);
    }

    /// <summary>The name of the chord the selected notes play (FR-I13).</summary>
    public static string NameOfSelection(RollModel model, IEnumerable<SelectedItem> selection, int keySignature) =>
        NameOf(selection.Select(model.Find).OfType<RollNote>().Where(note => !note.IsFaint).Select(note => note.Pitch), keySignature);

}
