using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// How the empty end of a bar is filled with rests so it reads like a printed score: the rests end at the beats of the time signature (a quarter in
/// 4/4 and 3/4, an eighth in 5/8, a dotted quarter in 6/8, 9/8 and 12/8), and a longer rest (two beats, a whole bar) starts only where a rest of that
/// length would start in the bar (a half rest on beat 1 or 3 of 4/4, never on beat 2).
/// </summary>
internal static class RestGrouping
{
    private const int CompoundGroupBeats = 3;
    private const int ShortestCompoundUnit = 8;

    // The shortest rest (a 1/128); a place or a time off this grid cannot be grouped by beats.
    private const int PlaceGridTicks = 30;

    /// <summary>The ticks one beat group of the bar is long.</summary>
    internal static int GroupTicks(MasterBar masterBar)
    {
        int unit = BeatChunker.TicksPerWhole / (int)masterBar.TimeSignatureDenominator;
        bool isCompound = masterBar.TimeSignatureDenominator >= ShortestCompoundUnit && masterBar.TimeSignatureNumerator % CompoundGroupBeats == 0 && masterBar.TimeSignatureNumerator > CompoundGroupBeats;
        return isCompound ? unit * CompoundGroupBeats : unit;
    }

    /// <summary>The rests (written length, dots) that fill <paramref name="gap"/> ticks of the bar from <paramref name="start"/> ticks after the bar start, in order.</summary>
    internal static List<(Duration Duration, int Dots)> Pieces(MasterBar masterBar, int start, int gap)
    {
        int group = GroupTicks(masterBar);
        var pieces = new List<(Duration Duration, int Dots)>();
        int position = start;
        int end = start + gap;
        while (position < end)
        {
            int toBoundary = (group - (position % group)) % group;
            int groupsLeft = (end - position) / group;
            int take = toBoundary > 0 ? Math.Min(toBoundary, end - position) : GroupsToTake(position, group, groupsLeft) * group;
            take = take > 0 ? take : end - position;
            pieces.AddRange(BeatChunker.RestPieces(take).Select(piece => (piece.Duration, piece.Dots)));
            position += take;
        }

        return pieces;
    }

    /// <summary>The rests that fill <paramref name="ticks"/> of the voice from the beat at <paramref name="index"/> on, grouped by the beats of the bar.</summary>
    internal static List<(Duration Duration, int Dots)> At(Voice voice, int index, int ticks)
    {
        var before = voice.Beats.Take(index).Where(beat => beat.GraceType == GraceType.None).ToList();
        int place = before.Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots));
        int barTicks = voice.Beats.Where(beat => beat.GraceType == GraceType.None).Sum(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)) + ticks;
        return Fill(voice.Bar.MasterBar, place, ticks, barTicks, before.Any(VoiceFlow.IsTuplet));
    }

    /// <summary>
    /// The same for a place that is known: <paramref name="place"/> ticks after the start of a bar that holds <paramref name="barTicks"/>. A pickup bar
    /// is the end of a full bar. After a tuplet, or off the grid, the longest rests come first, so no time is lost.
    /// </summary>
    internal static List<(Duration Duration, int Dots)> Fill(MasterBar masterBar, int place, int ticks, int barTicks, bool isAfterTuplet)
    {
        if (ticks <= 0 || isAfterTuplet || place % PlaceGridTicks != 0 || ticks % PlaceGridTicks != 0)
        {
            return BeatChunker.RestPieces(Math.Max(ticks, 0)).Select(piece => (piece.Duration, piece.Dots)).ToList();
        }

        int fullBarTicks = (int)masterBar.TimeSignatureNumerator * (BeatChunker.TicksPerWhole / (int)masterBar.TimeSignatureDenominator);
        int missingAtStart = masterBar.IsAnacrusis ? Math.Max(fullBarTicks - barTicks, 0) : 0;
        return Pieces(masterBar, place + missingAtStart, ticks);
    }

    /// <summary>The most beat groups that one rest can cover from this position: it must be one written rest, and start where a rest of its length starts.</summary>
    private static int GroupsToTake(int position, int group, int groupsLeft)
    {
        for (int groups = groupsLeft; groups > 1; groups--)
        {
            int ticks = groups * group;
            if (position % ticks == 0 && BeatChunker.RestPieces(ticks).Count == 1)
            {
                return groups;
            }
        }

        return groupsLeft > 0 ? 1 : 0;
    }
}
