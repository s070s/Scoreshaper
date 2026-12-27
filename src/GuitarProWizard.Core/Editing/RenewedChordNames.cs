using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The chord names a pitch tool writes anew: a name that named exactly the notes of its beat gets the name of the new notes. Any other name
/// (above a melody, a part of the chord, a name that cannot be read) names the harmony of the band and stays. A chord box keeps its drawing.
/// </summary>
internal sealed class RenewedChordNames
{
    private readonly HashSet<Beat> namedExactly = [];
    private readonly List<(Beat Beat, string? ChordId)> namesBefore = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];

    /// <summary>The sentence about the names that fitted their notes before and have no fitting new one; "" for none.</summary>
    public string Sentence { get; private set; } = "";

    /// <summary>Called before the first note is written, with the beats whose sounding notes were all selected.</summary>
    public void Remember(IEnumerable<Beat> beats)
    {
        namedExactly.Clear();
        namesBefore.Clear();
        addedChords.Clear();
        Sentence = "";
        namedExactly.UnionWith(beats.Where(beat => !beat.Voice.Bar.Staff.IsPercussion && Names(beat.Chord?.Name, SoundingPitches(beat))));
    }

    /// <summary>Called after the notes were written, with the beats that moved.</summary>
    public void Renew(IEnumerable<Beat> moved)
    {
        int unfitting = 0;
        foreach (var beat in moved.Where(namedExactly.Contains))
        {
            string oldName = beat.Chord!.Name;
            var pitches = SoundingPitches(beat);
            if (Names(oldName, pitches))
            {
                continue;
            }

            string? name = NameFor(beat, pitches, oldName);
            if (name is null)
            {
                unfitting++;
                continue;
            }

            namesBefore.Add((beat, beat.ChordId));
            beat.ChordId = ChordNaming.IdFor(beat, name, addedChords);
        }

        Sentence = UnfittingSentence(unfitting);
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

    /// <summary>A dead note (x) is no tone of the chord.</summary>
    private static List<int> SoundingPitches(Beat beat) => [.. beat.Notes.Where(note => !MovePlanner.IsDeadNote(note)).Select(note => (int)note.RealValue)];

    /// <summary>Whether the tones of the name are the same set as the tones of the pitches.</summary>
    private static bool Names(string? name, List<int> pitches)
    {
        if (pitches.Count == 0 || BarChords.Parse(name) is not { } spec)
        {
            return false;
        }

        var tones = ChordTones.PitchClasses(spec).ToHashSet();
        if (spec.Bass is { } bass)
        {
            tones.Add(bass);
        }

        return tones.SetEquals(pitches.Select(ClassOf));
    }

    /// <summary>The name of the new notes, with a power chord for two tones a fifth apart; null when they make no chord.</summary>
    private static string? NameFor(Beat beat, List<int> pitches, string oldName)
    {
        if (pitches.Count == 0)
        {
            return null;
        }

        // In a key with sharps or flats the name is spelled like the key; in C major like the old name.
        bool useFlats = KeySpelling.FlatsOfSignature((int)beat.Voice.Bar.KeySignature) ?? oldName.Skip(1).FirstOrDefault() == 'b';
        return ChordFit.NameOf(pitches, useFlats) ?? PowerName(pitches, useFlats);
    }

    private static string? PowerName(List<int> pitches, bool useFlats)
    {
        var tones = pitches.Select(ClassOf).ToHashSet();
        int bass = ClassOf(pitches.Min());
        foreach (int root in tones)
        {
            var spec = new ChordSpec(root, ChordQualities.Power) { Bass = bass };
            if (tones.SetEquals(ChordTones.PitchClasses(spec)))
            {
                return ChordLabel.Name(spec, useFlats);
            }
        }

        return null;
    }

    private static int ClassOf(int pitch) => pitch % MusicLimits.SemitonesPerOctave;

    private static string UnfittingSentence(int count) => count switch
    {
        0 => "",
        1 => "1 chord name no longer fits its notes: Name from notes writes new ones.",
        _ => $"{count} chord names no longer fit their notes: Name from notes writes new ones.",
    };
}
