using AlphaTab.Model;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Cuts the beats of a voice's bar into its tuplet groups. A run of beats of one ratio is read from its first beat: beats whose written lengths add up to the
/// notes of the ratio times the shortest one are a group (three eighths, a quarter and an eighth, six sixteenths of 6:4). Where that does not work, the group
/// ends at the first beat, at least the second, where the lengths add up to the notes of the ratio times any plain note value (a dotted eighth, a sixteenth
/// and an eighth in 3:2); one dotted note may be such a group alone. What fits neither way is one incomplete group. Grace notes neither end a run nor count.
/// </summary>
internal static class TupletGroups
{
    /// <summary>The groups in the order of the beats; a group also holds the grace beats between its own beats.</summary>
    public static List<List<Beat>> Of(IEnumerable<Beat> voiceBeats)
    {
        var beats = voiceBeats.ToList();
        var groups = new List<List<Beat>>();
        var run = new List<Beat>();
        foreach (var beat in beats.Where(beat => beat.GraceType == GraceType.None))
        {
            if (run.Count > 0 && !(VoiceFlow.IsTuplet(beat) && VoiceFlow.IsSameTuplet(run[0], beat)))
            {
                groups.AddRange(Cut(run));
                run = [];
            }

            if (VoiceFlow.IsTuplet(beat))
            {
                run.Add(beat);
            }
        }

        groups.AddRange(Cut(run));
        return groups.Select(group => WithGraceBeats(beats, group)).ToList();
    }

    /// <summary>Whether the beats of one group (grace notes apart) fill it: false for a group that lacks notes.</summary>
    public static bool IsComplete(IReadOnlyList<Beat> group)
    {
        var lengths = group.Select(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)).ToList();
        int notes = (int)group[0].TupletNumerator;
        return SizeByShortest(lengths, notes) > 0 || SizeByPlainValue(lengths, notes, group[0].Dots > 0) > 0;
    }

    private static List<Beat> WithGraceBeats(List<Beat> beats, List<Beat> group)
    {
        int first = beats.IndexOf(group[0]);
        return beats.GetRange(first, beats.IndexOf(group[^1]) - first + 1);
    }

    private static IEnumerable<List<Beat>> Cut(List<Beat> run)
    {
        int start = 0;
        while (start < run.Count)
        {
            var left = run.Skip(start).ToList();
            var lengths = left.Select(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)).ToList();
            int notes = (int)left[0].TupletNumerator;
            int size = SizeByShortest(lengths, notes);
            if (size == 0)
            {
                size = SizeByPlainValue(lengths, notes, left[0].Dots > 0);
            }

            size = size == 0 ? left.Count : size;
            yield return left.GetRange(0, size);
            start += size;
        }
    }

    /// <summary>How many beats from the front are as long as the ratio's notes of the shortest of them; 0 when this rule does not work.</summary>
    private static int SizeByShortest(List<int> lengths, int notes)
    {
        for (int count = 1; count <= lengths.Count; count++)
        {
            var front = lengths.GetRange(0, count);
            int shortest = front.Min();
            int sum = front.Sum();
            if (sum > notes * shortest || front.Any(length => length % shortest != 0))
            {
                return 0;
            }

            if (sum == notes * shortest)
            {
                return count;
            }
        }

        return 0;
    }

    /// <summary>How many beats from the front are as long as the ratio's notes of a plain note value; 0 when there is no such point.</summary>
    internal static int SizeByPlainValue(List<int> lengths, int notes, bool isFirstDotted)
    {
        for (int count = 2; count <= lengths.Count; count++)
        {
            if (IsPlainPlaces(lengths.GetRange(0, count).Sum(), notes))
            {
                return count;
            }
        }

        return isFirstDotted && IsPlainPlaces(lengths[0], notes) ? 1 : 0;
    }

    /// <summary>Whether beats of this written length together are the notes of the ratio times a plain note value.</summary>
    internal static bool IsPlainPlaces(int ticks, int notes) => notes > 1 && ticks % notes == 0 && MeterGrid.LengthOf(ticks / notes) is { Dots: 0 };
}
