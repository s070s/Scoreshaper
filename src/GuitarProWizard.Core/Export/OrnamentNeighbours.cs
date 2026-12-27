using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes turns and mordents play the notes next to the written one in the key of the bar. alphaTab takes the lower one always a half step below and the upper one
/// from a table for C major, so those short notes get another key in the MIDI that alphaTab generated; their times stay. A drum staff and a song without
/// ornaments are not touched.
/// </summary>
internal static class OrnamentNeighbours
{
    // The semitones up that alphaTab takes for each note from C to B; down it always takes one.
    private static readonly int[] AlphaTabStepsUp = [2, 2, 2, 1, 1, 2, 2, 2, 2, 2, 1, 1];

    // The longest short note alphaTab writes for a turn (a third of a sixteenth) and for a mordent (a thirty-second).
    private const int TurnNoteTicks = 80;
    private const int MordentNoteTicks = 120;
    private const int SemitonesPerFifth = 7;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var passes = new PlayedPasses(lookup);
        var claimed = new HashSet<NoteOnEvent>();
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            var notes = track.Staves.Where(staff => !staff.IsPercussion).SelectMany(staff => staff.Bars)
                .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
                .Where(note => note.Ornament != NoteOrnament.None).ToList();
            if (notes.Count == 0)
            {
                continue;
            }

            var index = new NotePerformanceMidi.TrackIndex(midiFile.Tracks[(int)track.Index]);
            foreach (var note in notes)
            {
                foreach (var pass in passes.Of(note.Beat.Voice.Bar))
                {
                    double start = pass.Start + OpeningGraces.HeardStart(note.Beat, pass.Start) + tickShift + (NotePerformances.Get(note)?.OffsetTicks ?? 0);
                    Move(note, start, index, pairs, claimed);
                }
            }
        }
    }

    private static void Move(
        Note note, double start, NotePerformanceMidi.TrackIndex index, Dictionary<NoteOnEvent, NoteOffEvent> pairs, HashSet<NoteOnEvent> claimed)
    {
        bool isTurn = note.Ornament is NoteOrnament.Turn or NoteOrnament.InvertedTurn;
        int longest = isTurn ? TurnNoteTicks : MordentNoteTicks;
        int key = (int)NotePerformanceMidi.KeyOf(note);
        var (above, below) = NeighboursOf(note, key);
        // Both are looked up before either is changed, so a changed note is never taken for the other one.
        var up = ShortNoteOf(key + AlphaTabStepsUp[key % MusicLimits.SemitonesPerOctave], start, longest, index, pairs, claimed);
        var down = ShortNoteOf(key - 1, start, longest, index, pairs, claimed);
        GiveKey(up, above, pairs);
        GiveKey(down, below, pairs);
    }

    private static NoteOnEvent? ShortNoteOf(
        int wanted, double start, int longest, NotePerformanceMidi.TrackIndex index, Dictionary<NoteOnEvent, NoteOffEvent> pairs, HashSet<NoteOnEvent> claimed)
    {
        // The second short note of a turn starts two lengths after the first; one tick is left for rounding.
        var found = index.OnByKey.GetValueOrDefault(wanted)?.FirstOrDefault(on => !claimed.Contains(on)
            && on.Tick >= start - 1 && on.Tick <= start + (2 * longest) + 1
            && pairs.TryGetValue(on, out var off) && off.Tick - on.Tick <= longest + 1);
        if (found is not null)
        {
            claimed.Add(found);
        }

        return found;
    }

    private static void GiveKey(NoteOnEvent? on, int key, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        if (on is null)
        {
            return;
        }

        on.NoteKey = key;
        pairs[on].NoteKey = key;
    }

    /// <summary>The next note name above and below in the major scale of the bar's key signature; a note outside it goes by the letter it is spelled with.</summary>
    private static (int Above, int Below) NeighboursOf(Note note, int key)
    {
        int fifths = (int)note.Beat.Voice.Bar.KeySignature;
        int root = KeyNames.Modulo(fifths * SemitonesPerFifth, MusicLimits.SemitonesPerOctave);
        var scale = new ScaleChoice(ScaleTable.All[0], root);
        bool isFlat = note.AccidentalMode is NoteAccidentalMode.ForceFlat or NoteAccidentalMode.ForceDoubleFlat
            || (note.AccidentalMode == NoteAccidentalMode.Default && fifths < 0);
        int letter = scale.Scale.Contains(scale.Root, key) ? key : key + (isFlat ? 1 : -1);
        return (DiatonicStep.Step(letter, scale, 1, OutsideDirection.Up), DiatonicStep.Step(letter, scale, -1, OutsideDirection.Up));
    }
}
