using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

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

    /// <summary>A bar that was written out for a merge of tracks: what it held before, so Undo can give it back.</summary>
    internal sealed record WrittenOutBar(Bar Bar, SimileMark Mark, List<Voice> Voices);

    /// <summary>
    /// Before the staves of a song are merged into one: a bar keeps its sign only when every one of the staves has the same
    /// sign there, because the merged bar then repeats all of them. Every other marked bar gets its own copies of the voices
    /// it plays, so its music is in the bar when the voices are put together.
    /// </summary>
    internal static List<WrittenOutBar> WriteOutForMerge(IReadOnlyList<Staff> staves) =>
        WriteOutBars(staves, bar => !SignStays(staves, (int)bar.Index));

    /// <summary>Before bars are cut into pieces: every marked bar gets its notes, because "the bar before" would then be only a piece of it.</summary>
    internal static void WriteOutEveryMark(Score score)
    {
        foreach (var track in score.Tracks)
        {
            WriteOutBars([.. track.Staves], _ => true);
        }
    }

    private static List<WrittenOutBar> WriteOutBars(IReadOnlyList<Staff> staves, Func<Bar, bool> losesItsSign)
    {
        // Looked up for every bar before the first sign comes off, because a sign can lead back through other signs.
        var marked = staves.SelectMany(staff => staff.Bars)
            .Where(bar => bar.SimileMark != SimileMark.None && losesItsSign(bar))
            .Select(bar => (Bar: bar, Played: PlayedBar(bar)))
            .ToList();
        return WriteOutMarked(marked);
    }

    /// <summary>
    /// Before the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> are laid out again: every marked bar among them, and every marked
    /// bar behind them that plays one of them, gets its own copies of the voices it plays, as the music of those bars moves.
    /// </summary>
    internal static List<WrittenOutBar> WriteOutForLayout(IEnumerable<Staff> staves, int firstBar, int lastBar)
    {
        bool IsTouched(Bar bar) => bar.Index <= lastBar || (PlayedBar(bar).Index >= firstBar && PlayedBar(bar).Index <= lastBar);
        var marked = staves.SelectMany(staff => staff.Bars.Skip(firstBar))
            .Where(bar => bar.SimileMark != SimileMark.None && IsTouched(bar))
            .Select(bar => (Bar: bar, Played: PlayedBar(bar)))
            .ToList();
        return WriteOutMarked(marked);
    }

    /// <summary>
    /// Before bars are put in, taken out or joined: <paramref name="newOrder"/> names for every place of the song after the change the bar that stands there
    /// now (null for a new or joined bar). A marked bar that would play another bar then gets its own copies of the voices it plays now, and so does every
    /// bar <paramref name="alsoWritten"/> names.
    /// </summary>
    internal static List<WrittenOutBar> WriteOutForNewOrder(IEnumerable<Staff> staves, IReadOnlyList<int?> newOrder, Func<Bar, bool>? alsoWritten = null)
    {
        var places = new Dictionary<int, int>();
        for (int place = 0; place < newOrder.Count; place++)
        {
            if (newOrder[place] is { } index)
            {
                places[index] = place;
            }
        }

        bool LosesItsSign(Bar bar) =>
            alsoWritten?.Invoke(bar) == true || (places.TryGetValue((int)bar.Index, out int place) && !KeepsItsSign(bar.Staff, newOrder, place));
        var marked = staves.SelectMany(staff => staff.Bars)
            .Where(bar => bar.SimileMark != SimileMark.None && LosesItsSign(bar))
            .Select(bar => (Bar: bar, Played: PlayedBar(bar)))
            .ToList();
        return WriteOutMarked(marked);
    }

    /// <summary>
    /// Whether the marked bar that stands at <paramref name="place"/> of the new order plays the same bar there as now. The two bars of a two-bar sign keep
    /// it only together.
    /// </summary>
    internal static bool KeepsItsSign(Staff staff, IReadOnlyList<int?> newOrder, int place)
    {
        var mark = staff.Bars[newOrder[place]!.Value].SimileMark;
        int partner = mark switch
        {
            SimileMark.FirstOfDouble => 1,
            SimileMark.SecondOfDouble => -1,
            _ => 0,
        };
        if (partner == 0)
        {
            return PlaysTheSameBar(staff, newOrder, place);
        }

        int other = place + partner;
        bool isTogether = other >= 0 && other < newOrder.Count && newOrder[other] == newOrder[place] + partner;
        return isTogether && PlaysTheSameBar(staff, newOrder, place) && PlaysTheSameBar(staff, newOrder, other);
    }

    private static bool PlaysTheSameBar(Staff staff, IReadOnlyList<int?> newOrder, int place)
    {
        var bar = staff.Bars[newOrder[place]!.Value];
        int at = place;
        while (newOrder[at] is { } index)
        {
            int back = BarsBack(staff.Bars[index].SimileMark);
            if (back == 0 || at < back)
            {
                break;
            }

            at -= back;
        }

        return newOrder[at] == (int)PlayedBar(bar).Index;
    }

    private static List<WrittenOutBar> WriteOutMarked(List<(Bar Bar, Bar Played)> marked)
    {
        if (marked.Count == 0)
        {
            return [];
        }

        var ids = new IdSource(marked[0].Bar.Staff.Track.Score).ScanNow();
        var written = new List<WrittenOutBar>();
        foreach (var (bar, played) in marked)
        {
            written.Add(new WrittenOutBar(bar, bar.SimileMark, [.. bar.Voices]));
            bar.SimileMark = SimileMark.None;
            if (played != bar)
            {
                var oldBeats = bar.Voices.SelectMany(voice => voice.Beats).ToList();
                CopyVoices(played, bar, ids);
                KeepOwnSounds(oldBeats, SoundPlace.HeardBeat(bar));
                // A tie into the played bar came from the bar before that one, which is not the bar before this one.
                PartFixer.ClearTieDestinations(bar);
            }
        }

        AddVoiceCommand.Finish([.. written.Select(entry => entry.Bar)]);
        return written;
    }

    /// <summary>Gives the written-out bars their signs and old voices back.</summary>
    internal static void PutBack(IReadOnlyList<WrittenOutBar> written)
    {
        if (written.Count == 0)
        {
            return;
        }

        foreach (var (bar, mark, voices) in written)
        {
            bar.Voices.Clear();
            voices.ForEach(bar.AddVoice);
            bar.SimileMark = mark;
        }

        AddVoiceCommand.Finish([.. written.Select(entry => entry.Bar)]);
    }

    /// <summary>The sign of this bar is the same on every staff; for a two-bar sign, the sign of the other bar too.</summary>
    private static bool SignStays(IReadOnlyList<Staff> staves, int barIndex)
    {
        int partner = barIndex + staves[0].Bars[barIndex].SimileMark switch
        {
            SimileMark.FirstOfDouble => 1,
            SimileMark.SecondOfDouble => -1,
            _ => 0,
        };
        return IsSameOnEveryStaff(staves, barIndex) && IsSameOnEveryStaff(staves, partner);
    }

    private static bool IsSameOnEveryStaff(IReadOnlyList<Staff> staves, int barIndex) =>
        barIndex >= 0 && barIndex < staves[0].Bars.Count && staves.All(staff => staff.Bars[barIndex].SimileMark == staves[0].Bars[barIndex].SimileMark);

    /// <summary>A sound change or a text that stood on the marked bar itself stays with it.</summary>
    internal static void KeepOwnSounds(IReadOnlyList<Beat> oldBeats, Beat? first)
    {
        if (first is null)
        {
            return;
        }

        foreach (var automation in oldBeats.SelectMany(beat => beat.Automations))
        {
            if (!first.Automations.Any(own => own.Type == automation.Type))
            {
                first.Automations.Add(automation);
            }
        }

        first.Text ??= oldBeats.Select(beat => beat.Text).FirstOrDefault(text => text is not null);
    }

    /// <summary>Copies, not moves: several marked bars can play the same bar. The saved file needs every id once.</summary>
    private static void CopyVoices(Bar from, Bar to, IdSource ids)
    {
        to.Voices.Clear();
        foreach (var voice in from.Voices)
        {
            var copy = new Voice { Id = ids.TakeVoiceId() };
            to.AddVoice(copy);
            foreach (var beat in voice.Beats)
            {
                copy.AddBeat(CopyOf(beat, ids));
            }

            NoteCommand.RenumberCopiedNotes(copy.Beats, ids);
        }
    }

    private static Beat CopyOf(Beat beat, IdSource ids)
    {
        var copy = BeatSnapshot.Copy(beat);
        copy.Id = ids.TakeBeatId();
        foreach (var note in copy.Notes)
        {
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        return copy;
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
