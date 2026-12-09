using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>One written length of a beat: its note value, dots and tuplet.</summary>
internal sealed record BeatLength(Duration Duration, int Dots, int TupletNumerator = 1, int TupletDenominator = 1);

/// <summary>
/// One new beat of a split chord: the written length (more than one length means the first sounds and the others are tied to it), the notes of
/// the chord it keeps (indexes into the beat's notes), what it does to its first piece, and what it does to every piece.
/// </summary>
internal sealed record BeatSlice(IReadOnlyList<BeatLength> Lengths, IReadOnlyList<int> NoteIndexes, Action<Beat>? Style = null, Action<Beat>? EveryPiece = null)
{
    /// <summary>A slice of this many ticks written with plain lengths (tied when one length is not enough); null when the ticks cannot be written exactly.</summary>
    public static BeatSlice? Plain(int ticks, IReadOnlyList<int> noteIndexes, Action<Beat>? style = null, Action<Beat>? everyPiece = null)
    {
        var pieces = BeatChunker.RestPieces(ticks);
        if (pieces.Count == 0 || pieces.Sum(piece => piece.Ticks) != ticks)
        {
            return null;
        }

        return new BeatSlice([.. pieces.Select(piece => new BeatLength(piece.Duration, piece.Dots))], noteIndexes, style, everyPiece);
    }
}

/// <summary>
/// What the commands that cut a chord's beat into several beats (Chord to Arpeggio, a strum rhythm) share: the selected chords, the check that a
/// beat can be cut, the cut, and the undo. The beat keeps its place and its whole length: the new beats fill exactly the time it had. A beat that is
/// not a chord (fewer than <c>fewestNotes</c> notes, two for chords, one for single notes) is left; a beat that cannot be cut (a tied note, a tuplet, a grace note, drums, or a plan the beat's length does
/// not allow) is skipped and named. Nothing is written when no beat can be cut.
/// </summary>
internal sealed class BeatSplitter(int fewestNotes = 2, string leftNoun = "chord")
{
    private const int MostSkippedNamed = 5;

    private BeatSnapshot? snapshot;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];

    /// <summary>Cuts the chords of the selected beats as <paramref name="plan"/> says (null = this beat's length does not allow the plan).</summary>
    public EditResult Apply(Score score, IReadOnlyList<SelectedItem> items, Func<Beat, IReadOnlyList<BeatSlice>?> plan)
    {
        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var planned = new List<(Beat Beat, IReadOnlyList<BeatSlice> Slices)>();
        var skipped = new List<Beat>();
        int left = 0;
        foreach (var beat in beats)
        {
            if (beat.Notes.Count < fewestNotes)
            {
                left++;
                continue;
            }

            var slices = CanCut(beat) ? plan(beat) : null;
            if (slices is null)
            {
                skipped.Add(beat);
            }
            else
            {
                planned.Add((beat, slices));
            }
        }

        string sentence = Sentence(skipped, left);
        if (planned.Count == 0)
        {
            return EditResult.Refused(sentence.Length > 0 ? sentence : (fewestNotes > 1 ? "Select chords (beats with two or more notes) first." : "Select notes first."));
        }

        voiceSizes = [.. planned.Select(entry => entry.Beat.Voice).Distinct().Select(voice => (voice, voice.Beats.Count))];
        snapshot = BeatSnapshot.Take(voiceSizes.SelectMany(entry => entry.Voice.Beats));
        bars = [.. voiceSizes.Select(entry => entry.Voice.Bar).Distinct()];

        double nextBeatId = RhythmCommand.NextBeatId(planned[0].Beat.Voice);
        double nextNoteId = NoteCommand.NextNoteId(planned[0].Beat);
        foreach (var (beat, slices) in planned)
        {
            Cut(beat, slices, ref nextBeatId, ref nextNoteId);
        }

        foreach (var (voice, _) in voiceSizes)
        {
            RhythmCommand.Renumber(voice, 0);
        }

        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars);
        if (barProblem.Length > 0)
        {
            Undo();
            return EditResult.Refused(barProblem);
        }

        NoteCommand.RefreshBars(bars);
        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        return sentence.Length > 0 ? result with { Message = sentence } : result;
    }

    public void Undo()
    {
        foreach (var (voice, beatCount) in voiceSizes)
        {
            while (voice.Beats.Count > beatCount)
            {
                voice.Beats.RemoveAt(voice.Beats.Count - 1);
            }
        }

        snapshot!.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    private static bool CanCut(Beat beat) =>
        beat.Voice.Bar.Staff is { IsPercussion: false }
        && beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1
        && beat.GraceType == GraceType.None
        && beat.Notes.All(ChordWriting.IsRemovable);

    private static void Cut(Beat beat, IReadOnlyList<BeatSlice> slices, ref double nextBeatId, ref double nextNoteId)
    {
        var voice = beat.Voice;
        int lengthCount = slices.Sum(slice => slice.Lengths.Count);
        var spares = Enumerable.Range(1, lengthCount - 1).Select(_ => BeatSnapshot.Copy(beat)).ToList();
        var pieces = new List<(Beat Beat, BeatSlice Slice, int LengthIndex)>();
        int spareIndex = 0;
        foreach (var slice in slices)
        {
            for (int lengthIndex = 0; lengthIndex < slice.Lengths.Count; lengthIndex++)
            {
                bool isSource = pieces.Count == 0;
                pieces.Add((isSource ? beat : spares[spareIndex++], slice, lengthIndex));
            }
        }

        foreach (var (piece, slice, lengthIndex) in pieces)
        {
            bool isContinuation = lengthIndex > 0;
            KeepNotes(piece, slice.NoteIndexes);
            var length = slice.Lengths[lengthIndex];
            piece.Duration = length.Duration;
            piece.Dots = length.Dots;
            piece.TupletNumerator = length.TupletNumerator;
            piece.TupletDenominator = length.TupletDenominator;
            if (piece != beat)
            {
                RenumberNew(piece, voice, ref nextBeatId, ref nextNoteId);
            }

            if (isContinuation || piece != beat)
            {
                piece.Text = null;
                piece.ChordId = null;
                piece.Automations.Clear();
            }

            if (isContinuation)
            {
                piece.BrushType = BrushType.None;
                piece.Notes.ToList().ForEach(note => note.IsTieDestination = true);
            }
            else
            {
                slice.Style?.Invoke(piece);
            }

            slice.EveryPiece?.Invoke(piece);
        }

        int index = voice.Beats.IndexOf(beat);
        for (int next = 1; next < pieces.Count; next++)
        {
            voice.Beats.Insert(index + next, pieces[next].Beat);
        }
    }

    /// <summary>Takes out the notes the slice does not keep (the beat's other notes of the chord).</summary>
    private static void KeepNotes(Beat piece, IReadOnlyList<int> keep)
    {
        var drop = piece.Notes.Where((_, noteIndex) => !keep.Contains(noteIndex)).ToList();
        foreach (var note in drop)
        {
            piece.RemoveNote(note);
        }

        NoteCommand.NumberNotes(piece);
    }

    private static void RenumberNew(Beat piece, Voice voice, ref double nextBeatId, ref double nextNoteId)
    {
        piece.Voice = voice;
        piece.Id = nextBeatId++;
        foreach (var note in piece.Notes)
        {
            note.Id = nextNoteId++;
        }
    }

    private string Sentence(List<Beat> skipped, int left)
    {
        var sentences = new List<string>();
        if (skipped.Count > 0)
        {
            var named = skipped.Take(MostSkippedNamed).Select(beat => $"bar {beat.Voice.Bar.Index + 1} beat {beat.Index + 1}").ToList();
            string more = skipped.Count > MostSkippedNamed ? $" and {skipped.Count - MostSkippedNamed} more" : "";
            sentences.Add($"Skipped {skipped.Count} {(skipped.Count == 1 ? "beat" : "beats")} that cannot be cut this way (a tied note, a tuplet, drums, or a length that does not divide): {string.Join(", ", named)}{more}.");
        }

        if (left > 0)
        {
            sentences.Add($"Left {left} {(left == 1 ? "beat" : "beats")} that {(left == 1 ? "is" : "are")} not {(left == 1 ? "a " + leftNoun : leftNoun + "s")}.");
        }

        return string.Join(" ", sentences);
    }
}
