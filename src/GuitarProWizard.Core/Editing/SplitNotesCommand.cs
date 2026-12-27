using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where Split notes cuts a note.</summary>
public enum SplitPlace
{
    /// <summary>At the start of the beat the cursor is on.</summary>
    Cursor,

    /// <summary>At every beat of the bar (the time signature's beat: a quarter in 4/4, a dotted quarter in 6/8), counted from the bar start.</summary>
    Beats,

    /// <summary>At every point of a grid (1/4 to 1/64), counted from the bar start.</summary>
    Subdivision,
}

/// <summary>
/// Split notes: each selected note or chord that lasts across a split point is cut there into shorter notes that together last as long as it did,
/// each on its own beat (a new attack, or with <paramref name="isTied"/> the pieces after the first tied to the one before, as a tie written by hand). The split points are the cursor's beat start (<paramref name="cursorTick"/>, the song position in ticks), every beat of the
/// bar, or every point of a grid of <paramref name="stepTicks"/>, counted from the bar start. A note is cut where it crosses a point, never at its
/// own start or end. A chord is cut whole. Every piece has the notes' pitch, string and fret; a piece length that is not one written
/// note value is written as that value tied to the next (a longer one first), also when the pieces are attacked again. The exact MIDI sound length of a cut note is cleared (its length changed);
/// velocity, timing offset and pitch-wheel values are copied to every piece. A beat that cannot be cut (a tied note, a tuplet, a grace note, drums, a
/// length that cannot be written) is skipped and named in the message. Refused: nothing selected and a selection with no note over a split point. Undo puts every beat back.
/// </summary>
public sealed class SplitNotesCommand(IReadOnlyList<SelectedItem> items, SplitPlace place, int stepTicks, double cursorTick, bool isTied = false) : IEditCommand
{
    private readonly BeatSplitter splitter = new(1, "note");

    private KeptSwing? keptSwing;

    public string Description => "Split notes";

    public EditResult Apply(Score score)
    {
        if (place == SplitPlace.Subdivision && stepTicks <= 0)
        {
            return EditResult.Refused("Pick a subdivision to split at.");
        }

        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(score, items, beats);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var crossing = Crossing(beats);
        if (crossing.Count == 0)
        {
            return EditResult.Refused(NothingToCut);
        }

        var crossingItems = crossing.Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var bars = crossing.Select(beat => beat.Voice.Bar).Distinct().ToList();
        keptSwing = KeptSwing.Take(bars);
        var result = splitter.Apply(score, crossingItems, Plan);
        if (result.Success)
        {
            keptSwing.Settle(bars);
        }

        return result;
    }

    public void Undo(Score score)
    {
        keptSwing?.Undo();
        keptSwing = null;
        splitter.Undo();
    }

    /// <summary>Why no note is cut: at the cursor the usual reason is that the cursor stands at the edge of the notes.</summary>
    internal string NothingToCut => place == SplitPlace.Cursor
        ? "The cursor stands at the edge of the selected notes. Put it on a note of another voice, or choose At every beat."
        : "No selected note lasts over a split point, so nothing was changed.";

    /// <summary>How many selected notes a split point cuts, for the window; <paramref name="problem"/> says why the selection cannot be read.</summary>
    internal int CountCutNotes(Score score, out string problem)
    {
        var beats = new List<Beat>();
        problem = ChordWriting.CollectBeats(score, items, beats);
        return problem.Length > 0 ? 0 : Crossing(beats).Sum(beat => beat.Notes.Count);
    }

    private List<Beat> Crossing(List<Beat> beats) => [.. beats.Where(beat => beat.Notes.Count > 0 && CutPoints(beat).Count > 0)];

    /// <summary>The ticks from the bar start where the note is cut: the split points strictly inside the beat.</summary>
    private List<int> CutPoints(Beat beat)
    {
        // The written place: a grace note delays the sound of its note, not its place on the page.
        var (start, end) = TupletTime.WrittenSpan(beat);
        var masterBar = beat.Voice.Bar.MasterBar;
        if (place == SplitPlace.Cursor)
        {
            int cursor = (int)Math.Round(cursorTick - masterBar.Start);
            return cursor > start && cursor < end ? [cursor] : [];
        }

        int step = place == SplitPlace.Beats ? MeterGrid.BeatTicks(masterBar) : stepTicks;
        var points = new List<int>();
        for (int point = (start / step + 1) * step; point < end; point += step)
        {
            points.Add(point);
        }

        return points;
    }

    /// <summary>One slice per piece (a new attack each), or one slice with all lengths when tied; null when a piece cannot be written (the beat is skipped).</summary>
    private IReadOnlyList<BeatSlice>? Plan(Beat beat)
    {
        var (start, end) = TupletTime.WrittenSpan(beat);
        List<int> edges = [start, .. CutPoints(beat), end];
        var allNotes = Enumerable.Range(0, beat.Notes.Count).ToList();
        var slices = new List<BeatSlice>();
        for (int index = 0; index + 1 < edges.Count; index++)
        {
            var slice = BeatSlice.Plain(edges[index + 1] - edges[index], allNotes, everyPiece: ClearSoundLength);
            if (slice is null)
            {
                return null;
            }

            slices.Add(slice);
        }

        // One slice with every length: the first sounds, the others are tied to it.
        return isTied ? [new BeatSlice([.. slices.SelectMany(slice => slice.Lengths)], allNotes, EveryPiece: ClearSoundLength)] : slices;
    }

    private static void ClearSoundLength(Beat piece)
    {
        foreach (var note in piece.Notes.Where(note => NotePerformances.Get(note)?.LengthTicks is not null))
        {
            NotePerformances.Set(note, NotePerformances.Get(note)! with { LengthTicks = null });
        }
    }
}
