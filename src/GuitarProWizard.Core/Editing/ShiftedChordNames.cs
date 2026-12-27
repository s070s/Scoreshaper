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

    /// <summary>The names the last move left as they were because they cannot be read, as a sentence; "" for none.</summary>
    public string NotMovedSentence { get; private set; } = "";

    /// <summary>A move by whole octaves leaves every name as it is.</summary>
    public void Move(IEnumerable<Beat> beats, int semitones)
    {
        namesBefore.Clear();
        addedChords.Clear();
        NotMovedSentence = "";
        if (semitones % MusicLimits.SemitonesPerOctave == 0)
        {
            return;
        }

        var unreadNames = new List<string>();
        foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.Chord?.Name)))
        {
            // In a key with sharps or flats the name is spelled like the key; in C major like the old name.
            var useFlats = KeySpelling.FlatsOfSignature((int)beat.Voice.Bar.KeySignature);
            if (ChordNames.CannotMove(beat.Chord!.Name))
            {
                unreadNames.Add(beat.Chord.Name);
            }

            string moved = ChordNames.Transpose(beat.Chord.Name, semitones, useFlats);
            if (moved != beat.Chord.Name)
            {
                namesBefore.Add((beat, beat.ChordId));
                beat.ChordId = ChordNaming.IdFor(beat, moved, addedChords);
            }
        }

        NotMovedSentence = ChordNames.NotMovedSentence(unreadNames);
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
