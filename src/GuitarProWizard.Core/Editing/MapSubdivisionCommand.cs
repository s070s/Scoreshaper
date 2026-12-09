using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Maps each selected note onto a subdivision: the beat (a single note or a whole chord) keeps its pitches and its start and becomes one beat of the
/// grid length; the rest of its old length becomes rests, so every bar keeps its length and the later music does not move (four quarter notes mapped
/// to sixteenths give each pitch on its first sixteenth, then three sixteenth rests). Rests are left as they are. A beat that cannot be mapped (the grid
/// length is as long as the beat or longer, it does not divide the beat, or the beat is tied, a tuplet or a grace note) stays and is named after the
/// run; nothing is written when no beat can be mapped. Undo puts every beat back.
/// </summary>
public sealed class MapSubdivisionCommand(IReadOnlyList<BeatPosition> positions, string grid) : RhythmCommand(positions)
{
    private const int MostNamed = 5;
    private const int TripletNotes = 3;
    private const int TripletInTimeOf = 2;
    private const int NoTuplet = 1;

    private readonly List<Beat> skipped = [];
    private int targetCount;

    public override string Description => $"Map to {grid}";

    public override EditResult Apply(Score score)
    {
        var result = base.Apply(score);
        if (result.Success)
        {
            return skipped.Count > 0 ? result with { Message = SkippedSentence() } : result;
        }

        if (targetCount > 0)
        {
            return result;
        }

        return EditResult.Refused(skipped.Count > 0 ? SkippedSentence() : "Select notes to map first.");
    }

    /// <summary>The selected beats with notes that can be mapped; the others with notes are collected in <see cref="skipped"/>.</summary>
    protected override List<Beat?> TargetBeats(Score score)
    {
        skipped.Clear();
        var targets = new List<Beat?>();
        foreach (var beat in base.TargetBeats(score))
        {
            bool isNote = beat is not null && beat.Notes.Count > 0;
            if (beat is not null && isNote && !CanMap(beat))
            {
                skipped.Add(beat);
            }
            else if (beat is null || isNote)
            {
                targets.Add(beat);
            }
        }

        targetCount = targets.Count;
        return targets;
    }

    protected override void Change(Beat beat)
    {
        var voice = beat.Voice;
        int index = voice.Beats.IndexOf(beat);
        int beatTicks = Ticks(beat.Duration, (int)beat.Dots);
        int gridTicks = QuantizeGrid.Ticks(grid);
        bool isTriplet = IsTriplet(gridTicks);
        int writtenTicks = isTriplet ? gridTicks * TripletNotes / TripletInTimeOf : gridTicks;
        var gridDuration = (Duration)(BeatChunker.TicksPerWhole / writtenTicks);
        MakeGridBeat(beat, gridDuration, isTriplet);

        // The rest of the old length is rests of the grid length, one per grid step (not the fewest rests).
        for (int step = 1; step < beatTicks / gridTicks; step++)
        {
            InsertRest(voice, ++index, gridDuration, 0);
            MakeGridBeat(voice.Beats[index], gridDuration, isTriplet);
        }
    }

    private static void MakeGridBeat(Beat beat, Duration duration, bool isTriplet)
    {
        beat.Duration = duration;
        beat.Dots = 0;
        beat.TupletNumerator = isTriplet ? TripletNotes : NoTuplet;
        beat.TupletDenominator = isTriplet ? TripletInTimeOf : NoTuplet;
    }

    /// <summary>A plain grid goes into a whole note 4, 8, 16, 32 or 64 times (a power of two); a triplet grid 6, 12, 24, 48 or 96 times.</summary>
    private static bool IsTriplet(int gridTicks)
    {
        int perWhole = BeatChunker.TicksPerWhole / gridTicks;
        return (perWhole & (perWhole - 1)) != 0;
    }

    /// <summary>
    /// The grid length is shorter than the beat and goes into it a whole number of times (a triplet grid in whole groups of three); the beat is not a
    /// tuplet, a grace note or tied.
    /// </summary>
    private bool CanMap(Beat beat)
    {
        int gridTicks = QuantizeGrid.Ticks(grid);
        int beatTicks = Ticks(beat.Duration, (int)beat.Dots);
        if (gridTicks <= 0 || gridTicks >= beatTicks || beatTicks % gridTicks != 0)
        {
            return false;
        }

        bool isWholeGroups = !IsTriplet(gridTicks) || beatTicks / gridTicks % TripletNotes == 0;
        return isWholeGroups && beat.GraceType == GraceType.None && Check(beat).Length == 0;
    }

    private string SkippedSentence()
    {
        var named = skipped.Take(MostNamed).Select(beat => $"bar {beat.Voice.Bar.Index + 1} beat {beat.Index + 1}").ToList();
        string more = skipped.Count > MostNamed ? $" and {skipped.Count - MostNamed} more" : "";
        return $"Left as {(skipped.Count == 1 ? "it is" : "they are")} (the grid length does not fit the beat, or the beat is tied or a tuplet): {string.Join(", ", named)}{more}.";
    }
}
