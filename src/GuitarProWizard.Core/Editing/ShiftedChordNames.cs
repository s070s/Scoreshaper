using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>Moves the chord names above beats along with their notes (Transpose, a lower tuning with the frets kept); an undo puts the names back.</summary>
internal sealed class ShiftedChordNames
{
    private readonly List<(Beat Beat, string? ChordId)> namesBefore = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];

    public int Count => namesBefore.Count;

    /// <summary>A move by whole octaves leaves every name as it is.</summary>
    public void Move(IEnumerable<Beat> beats, int semitones)
    {
        namesBefore.Clear();
        addedChords.Clear();
        if (semitones % MusicLimits.SemitonesPerOctave == 0)
        {
            return;
        }

        foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)))
        {
            // In a key with sharps or flats the name is spelled like the key; in C major like the old name.
            int signature = (int)beat.Voice.Bar.KeySignature;
            string moved = ChordNames.Transpose(beat.Chord!.Name, semitones, signature == 0 ? null : signature < 0);
            if (moved != beat.Chord.Name)
            {
                namesBefore.Add((beat, beat.ChordId));
                beat.ChordId = ChordNaming.IdFor(beat, moved, addedChords);
            }
        }
    }

    public void Undo()
    {
        foreach (var (beat, chordId) in namesBefore)
        {
            beat.ChordId = chordId;
        }

        foreach (var (staff, id) in addedChords)
        {
            staff.Chords!.Delete(id);
        }

        namesBefore.Clear();
        addedChords.Clear();
    }
}
