using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// A bar marked "repeat the previous bar" (or "the previous two bars") holds no notes of its own: Guitar Pro and
/// alphaTab play the bars just before it. In a part those bars may be missing (the part starts there) or different
/// (patterns, written-out repeats), so such a bar is written out in full with the notes it stands for.
/// </summary>
public static class SimileWriter
{
    /// <summary>For each bar of the staff: the index of the bar whose notes are played there.</summary>
    public static int[] FindPlayedBars(Staff staff) => staff.Bars.Select(bar => (int)PlayedBar(bar).Index).ToArray();

    /// <summary>
    /// The bar whose notes are played at this bar (alphaTab's playback rule): the bar itself, or for a marked bar the
    /// bar it repeats; the marked bar itself when the bars it points to do not exist.
    /// </summary>
    public static Bar PlayedBar(Bar bar)
    {
        var played = bar;
        while (true)
        {
            int back = BarsBack(played.SimileMark);
            var repeated = back switch
            {
                1 => played.PreviousBar,
                2 => played.PreviousBar?.PreviousBar,
                _ => null,
            };
            if (repeated == null)
            {
                return played;
            }

            played = repeated;
        }
    }

    /// <summary>Writes out every marked bar whose repeated bars are not right before it in the part.</summary>
    /// <returns>The number of notes added (the part then has that many more notes than its source bars).</returns>
    public static int WriteOut(Score part, IReadOnlyList<int> sourceBars, IReadOnlyList<int> trackIndexes, BarPool pool)
    {
        int notesAdded = 0;
        for (int partTrack = 0; partTrack < trackIndexes.Count; partTrack++)
        {
            var staves = part.Tracks[partTrack].Staves;
            for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
            {
                notesAdded += WriteOutStaff(staves[staffIndex], sourceBars, pool, trackIndexes[partTrack], staffIndex);
            }
        }

        return notesAdded;
    }

    private static int WriteOutStaff(Staff staff, IReadOnlyList<int> sourceBars, BarPool pool, int songTrack, int staffIndex)
    {
        int notesAdded = 0;
        for (int position = 0; position < sourceBars.Count; position++)
        {
            var bar = staff.Bars[position];
            if (bar.SimileMark == SimileMark.None || RepeatsBarsStillBeforeIt(staff, sourceBars, position))
            {
                continue;
            }

            int played = pool.PlayedBars[songTrack][staffIndex][sourceBars[position]];
            var repeated = pool.TakeCopyFor(played).Tracks[songTrack].Staves[staffIndex].Bars[played];
            notesAdded += ReplaceNotes(bar, repeated);
        }

        return notesAdded;
    }

    /// <summary>True when the bars the mark points back to are the same bars, directly before it, in the part too.</summary>
    private static bool RepeatsBarsStillBeforeIt(Staff staff, IReadOnlyList<int> sourceBars, int position)
    {
        var mark = staff.Bars[position].SimileMark;
        int back = BarsBack(mark);
        for (int step = 1; step <= back; step++)
        {
            if (position < step || sourceBars[position - step] != sourceBars[position] - step)
            {
                return false;
            }
        }

        // The second bar of a two-bar mark is drawn together with the first, so the first must still carry its mark.
        return mark != SimileMark.SecondOfDouble || staff.Bars[position - 1].SimileMark == SimileMark.FirstOfDouble;
    }

    /// <summary>Gives the bar the voices of the repeated bar and drops the mark. Returns how many notes it gained.</summary>
    private static int ReplaceNotes(Bar bar, Bar repeated)
    {
        int notesBefore = ScoreFacts.CountNotes(bar);
        ScoreFacts.CarryChords(repeated, repeated.Staff, bar.Staff);
        bar.Voices.Clear();
        foreach (var voice in repeated.Voices.ToList())
        {
            bar.AddVoice(voice);
        }

        bar.SimileMark = SimileMark.None;
        // A tie into the repeated bar came from the bar before it in the song, which is not the bar before it here.
        PartFixer.ClearTieDestinations(bar);
        return ScoreFacts.CountNotes(bar) - notesBefore;
    }

    private static int BarsBack(SimileMark mark) => mark switch
    {
        SimileMark.Simple => 1,
        SimileMark.FirstOfDouble or SimileMark.SecondOfDouble => 2,
        _ => 0,
    };
}
