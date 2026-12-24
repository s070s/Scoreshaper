using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Tracks;

/// <summary>
/// Takes the chord names of beats along to another staff, for both merges of tracks. A chord name is only a link to the chord list of its own staff, so it is
/// read and taken off before the beat moves (<see cref="Take"/>) and written into the new staff's list after the move (<see cref="Give"/>).
/// </summary>
internal sealed class MovedChordNames
{
    private sealed record MovedName(Beat Beat, string ChordId, Chord? Chord, ClipStaff From);

    private readonly List<MovedName> taken = [];
    private readonly List<(Staff Staff, string Id)> added = [];

    public void Take(IEnumerable<Beat> beats)
    {
        foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.ChordId)))
        {
            taken.Add(new MovedName(beat, beat.ChordId!, beat.Chord, ClipStaff.Of(beat.Voice.Bar.Staff)));
            beat.ChordId = null;
        }
    }

    /// <summary>The beats that are now on the staff get their names from its chord list; a box only when the strings are the same, else the name alone.</summary>
    public void Give(Staff target)
    {
        var targetStrings = ClipStaff.Of(target);
        // A beat that did not move (a voice with only rests is left behind) needs no name.
        foreach (var moved in taken.Where(moved => moved.Beat.Voice.Bar.Staff == target && !string.IsNullOrEmpty(moved.Chord?.Name)))
        {
            var chord = moved.Chord!;
            moved.Beat.ChordId = moved.From.SameStringsAs(targetStrings) && ChordWriting.HasDiagram(chord)
                ? ChordNaming.AddBoxChord(target, ChordNaming.Renamed(chord, chord.Name), added)
                : ChordNaming.IdFor(moved.Beat, chord.Name, added);
        }
    }

    /// <summary>Every beat gets its old link back and the added chords leave the staff.</summary>
    public void Restore()
    {
        foreach (var moved in taken)
        {
            moved.Beat.ChordId = moved.ChordId;
        }

        foreach (var (staff, id) in added)
        {
            staff.Chords!.Delete(id);
        }
    }
}
