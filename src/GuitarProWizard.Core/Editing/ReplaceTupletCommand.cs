using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Changes tuplets into another kind in one step: the selected beats become the new groups, the beats of their old groups that are not selected become
/// plain, and only the difference in time is taken from the rests behind the last of them, or written there as rests. The bar is checked once, at the end.
/// </summary>
public sealed class ReplaceTupletCommand(IReadOnlyList<BeatPosition> positions, int notes, int inTimeOf) : RhythmCommand(positions)
{
    private const int NoTuplet = -1; // alphaTab's value for a beat that is not in a tuplet

    /// <summary>The time no longer needed (negative: still needed), under the last changed beat of each bar and voice.</summary>
    private readonly Dictionary<Beat, int> gapAfter = [];

    private HashSet<Beat> selected = [];

    /// <summary>The selected beats and the rest of their old groups.</summary>
    private HashSet<Beat> affected = [];

    public override string Description => new TupletCommand(Positions, notes, inTimeOf).Description;

    protected override List<Beat?> TargetBeats(Score score)
    {
        var named = base.TargetBeats(score);
        if (named.Contains(null))
        {
            return named;
        }

        selected = named.OfType<Beat>().Where(beat => !IsGraceBeat(beat)).ToHashSet();
        var oldMembers = selected.Where(VoiceFlow.IsTuplet)
            .SelectMany(beat => TupletGroups.Of(beat.Voice.Beats).First(group => group.Contains(beat)))
            .Where(member => !IsGraceBeat(member));
        affected = [.. selected, .. oldMembers];
        return [.. affected];
    }

    protected override string Check(Beat beat)
    {
        string ratioProblem = CustomTuplet.Problem(notes, inTimeOf);
        if (ratioProblem.Length > 0)
        {
            return ratioProblem;
        }

        if (beat.IsEmpty)
        {
            return EmptyBarProblem;
        }

        return selected.Contains(beat) && !MakesWholeGroups(beat.Voice)
            ? $"Select whole groups of {notes} notes in a row with the same length for a {notes} in {inTimeOf} tuplet."
            : "";
    }

    /// <summary>Only a last beat before rests that go in lets go of the next note; every other tie stays.</summary>
    protected override IEnumerable<Beat> TiesToRelease(List<Beat> beats)
    {
        MeasureGaps(beats);
        return gapAfter.Where(entry => entry.Value > 0).Select(entry => entry.Key);
    }

    protected override void ReleaseTies(Beat beat) => beat.Notes.ToList().ForEach(TieRelease.ReleaseToAfter);

    protected override IEnumerable<Beat> ResultBeats(List<Beat> beats) => beats.Where(selected.Contains);

    protected override string BarRefusal(Bar bar, string barProblem) =>
        $"Bar {bar.Index + 1} has no room for this change: select all notes of the tuplet, or put a rest behind them.";

    protected override void Change(Beat beat)
    {
        bool isSelected = selected.Contains(beat);
        beat.TupletNumerator = isSelected ? notes : NoTuplet;
        beat.TupletDenominator = isSelected ? inTimeOf : NoTuplet;
        if (!gapAfter.TryGetValue(beat, out int gap))
        {
            return;
        }

        int insertAt = beat.Voice.Beats.IndexOf(beat) + 1;
        if (gap < 0)
        {
            UseRestsAfter(beat.Voice, insertAt, -gap, affected);
        }

        foreach (var piece in BeatChunker.RestPieces(Math.Max(gap, 0)))
        {
            InsertRest(beat.Voice, insertAt++, piece.Duration, piece.Dots, Ids);
        }
    }

    private bool MakesWholeGroups(Voice voice)
    {
        var counted = voice.Beats.Where(beat => !IsGraceBeat(beat)).ToList();
        var chosen = counted.Where(selected.Contains).ToList();
        int first = counted.IndexOf(chosen[0]);
        bool isInARow = chosen.Select((beat, rank) => counted.IndexOf(beat) - first == rank).All(isNext => isNext);
        return isInARow && TupletCommand.CutIntoGroups(chosen, notes) is not null;
    }

    private void MeasureGaps(List<Beat> beats)
    {
        gapAfter.Clear();
        foreach (var group in beats.GroupBy(beat => beat.Voice))
        {
            double before = group.Sum(TupletTime.ExactDuration);
            double after = group.Sum(NewDuration);
            gapAfter[group.MaxBy(beat => beat.Index)!] = (int)Math.Round(before - after);
        }
    }

    private double NewDuration(Beat beat)
    {
        double written = Ticks(beat.Duration, (int)beat.Dots);
        return selected.Contains(beat) ? written * inTimeOf / notes : written;
    }
}
