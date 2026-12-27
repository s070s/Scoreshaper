using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// All notes of one staff as the piano roll sees them, kept per bar so an edit re-reads only the bars it changed.
/// Every voice is in the model; the notes of voices other than the edited one are flagged faint. A bar marked to repeat the bars before it holds
/// faint copies of the notes it plays, which nothing can change there.
/// </summary>
public sealed class RollModel
{
    // alphaTab looks this many bars ahead for the next note on a string (Note.NextNoteOnSameLine), where a let-ring line ends.
    private const int SameStringSearchBars = 3;
    // The sign for the two bars before reaches this far back.
    private const int LongestRepeatBack = 2;
    private const int NoVoice = -1;

    private readonly int trackIndex;
    private readonly int staffIndex;
    private readonly int editedVoice;
    private List<RollNote>[] notesByBar = [];

    /// <summary>The longest reach seen in each bar: how far a note starting there can extend before or behind its written start.</summary>
    private long[] reachByBar = [];

    private long longestReach;

    // The edited staff of the song, for the key its note names are spelled in.
    private Staff? editedStaff;

    private RollModel(int trackIndex, int staffIndex, int editedVoice)
    {
        this.trackIndex = trackIndex;
        this.staffIndex = staffIndex;
        this.editedVoice = editedVoice;
        Time = RollTimeMap.From(new Score());
    }

    public RollTimeMap Time { get; private set; }

    /// <summary>The highest fret of the staff (the capo takes frets away).</summary>
    internal int HighestFret { get; private set; }

    public int TrackIndex => trackIndex;

    public int StaffIndex => staffIndex;

    /// <summary>The voice the roll edits (0-based); the notes of the other voices are faint.</summary>
    public int EditedVoice => editedVoice;

    /// <summary>How the staff writes its notes.</summary>
    internal NoteWriting Writing { get; private set; }

    public int NoteCount => notesByBar.Sum(notes => notes.Count);

    /// <summary>The lowest pitch of the edited voice, or null when it has no note.</summary>
    public int? LowestPitch => EditedNotes().Select(note => (int?)note.Pitch).Min();

    /// <summary>The highest pitch of the edited voice, or null when it has no note.</summary>
    public int? HighestPitch => EditedNotes().Select(note => (int?)note.Pitch).Max();

    public static RollModel Build(Score score, int trackIndex, int staffIndex, int editedVoice = 0)
    {
        var model = new RollModel(trackIndex, staffIndex, editedVoice);
        model.ReadAll(score);
        return model;
    }

    /// <summary>The notes whose written start is in the bar (all voices), sorted by start, then pitch.</summary>
    public IReadOnlyList<RollNote> NotesInBar(int bar) => notesByBar[bar];

    /// <summary>
    /// Every note that sounds at some moment of [fromTick, toTick) and has a pitch from lowPitch to highPitch (ends included),
    /// also a long note that started in an earlier bar.
    /// </summary>
    public IEnumerable<RollNote> NotesIn(long fromTick, long toTick, int lowPitch, int highPitch)
    {
        if (notesByBar.Length == 0 || toTick <= fromTick)
        {
            yield break;
        }

        int firstBar = Time.BarAt(fromTick - longestReach);
        int lastBar = Time.BarAt(toTick + longestReach);
        for (int bar = firstBar; bar <= lastBar; bar++)
        {
            foreach (var note in notesByBar[bar])
            {
                bool overlaps = note.Start < toTick && note.Start + Math.Max(note.SoundTicks, note.RingTicks) > fromTick;
                if (overlaps && note.Pitch >= lowPitch && note.Pitch <= highPitch)
                {
                    yield return note;
                }
            }
        }
    }

    /// <summary>
    /// True when the edited voice has a note of the pitch at the tick: written on the same 64th, as the layout groups notes into beats, or sounding there.
    /// A note that sounds a little late or early is still the note of its written place; a grace note takes no place.
    /// </summary>
    public bool HasNoteWrittenAt(long tick, int pitch)
    {
        if (notesByBar.Length == 0)
        {
            return false;
        }

        int bar = Time.BarAt(tick);
        long slot = SixtyFourthOf(tick, Time.BarStart(bar));
        return notesByBar[bar].Concat(NotesIn(tick, tick + 1, pitch, pitch))
            .Any(note => !note.IsFaint && !note.IsGrace && note.Pitch == pitch && (note.Start == tick || SixtyFourthOf(note.WrittenStart, Time.BarStart(bar)) == slot));
    }

    private static long SixtyFourthOf(long tick, long barStart) => (long)Math.Floor(((tick - barStart) / (double)LayoutPlanner.GridTicks) + 0.5);

    /// <summary>The note that the selection item addresses, or null.</summary>
    public RollNote? Find(SelectedItem item)
    {
        var position = item.Position;
        bool isInModel = position.Track == trackIndex && position.Staff == staffIndex && position.Bar >= 0 && position.Bar < notesByBar.Length;
        if (!isInModel || item.NoteKey is null)
        {
            return null;
        }

        return notesByBar[position.Bar].FirstOrDefault(note => note.Position == position && note.NoteKey == item.NoteKey);
    }

    /// <summary>
    /// Reads again the given bars and the bars before each whose notes can depend on them (a let-ring line, a tie chain). When the number of bars or the
    /// bars' places changed, everything is read again.
    /// </summary>
    public void RebuildBars(Score score, IReadOnlyList<int> bars)
    {
        var newTime = RollTimeMap.From(score);
        if (newTime.BarCount != notesByBar.Length || !newTime.HasSameBars(Time))
        {
            ReadAll(score);
            return;
        }

        var staff = StaffOf(score);
        foreach (int bar in BarsToReadAgain(staff, bars))
        {
            ReadBar(staff, bar);
        }

        UpdateLongestReach();
    }

    /// <summary>The bar of the edited staff that holds the tick.</summary>
    internal Bar BarAt(long tick) => editedStaff!.Bars[Time.BarAt(tick)];

    /// <summary>The note name with its octave, spelled by the key of the bar at the tick: "Bb4" in F major, else "A#4".</summary>
    public string PitchName(int pitch, long tick) => KeySpelling.NameWithOctave(pitch, BarAt(tick));

    private IEnumerable<RollNote> EditedNotes() => notesByBar.SelectMany(notes => notes).Where(note => !note.IsFaint);

    private Staff StaffOf(Score score) => score.Tracks[trackIndex].Staves[staffIndex];

    private void ReadAll(Score score)
    {
        Time = RollTimeMap.From(score);
        notesByBar = new List<RollNote>[Time.BarCount];
        reachByBar = new long[Time.BarCount];
        var staff = StaffOf(score);
        editedStaff = staff;
        Writing = StaffPitch.WritingOf(staff);
        HighestFret = BarRules.HighestFret(staff);
        for (int bar = 0; bar < Time.BarCount; bar++)
        {
            ReadBar(staff, bar);
        }

        UpdateLongestReach();
    }

    private void ReadBar(Staff staff, int bar)
    {
        var notes = new List<RollNote>();
        long barStart = Time.BarStart(bar);
        var played = SimileWriter.PlayedBar(staff.Bars[bar]);
        bool isRepeat = played != staff.Bars[bar];
        var notesToRead = played.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
        foreach (var note in notesToRead.Where(NoteLength.StartsSound))
        {
            var read = RollNote.Of(note, barStart, isRepeat ? NoVoice : editedVoice);
            notes.Add(isRepeat ? read with { IsRepeated = true } : read);
        }

        notes.Sort(CompareByStartThenPitch);
        notesByBar[bar] = notes;
        reachByBar[bar] = notes.Count == 0 ? 0 : notes.Max(Reach);
    }

    /// <summary>
    /// The bars to read: the given ones, each with the bars before it that alphaTab's search for the next note on a string reaches (a let-ring line ends
    /// there, and a tie that was just taken off has no link any more), and further back as long as the bar holds a tied note (its chain began earlier).
    /// </summary>
    private static SortedSet<int> BarsToReadAgain(Staff staff, IReadOnlyList<int> bars)
    {
        var result = new SortedSet<int>();
        foreach (int changed in bars.Where(bar => bar >= 0 && bar < staff.Bars.Count))
        {
            int bar = changed;
            result.Add(bar);
            while (bar > 0 && (bar > changed - SameStringSearchBars || HasTieDestination(staff.Bars[bar])))
            {
                bar--;
                result.Add(bar);
            }
        }

        foreach (int bar in result.ToList())
        {
            AddBarsThatRepeat(staff, bar, result);
        }

        return result;
    }

    // The marked bars after a bar read its notes, also over one unmarked bar (the sign for two bars).
    private static void AddBarsThatRepeat(Staff staff, int changed, SortedSet<int> result)
    {
        for (int next = changed + 1; next < staff.Bars.Count; next++)
        {
            if (staff.Bars[next].SimileMark != SimileMark.None)
            {
                result.Add(next);
            }
            else if (next >= changed + LongestRepeatBack)
            {
                return;
            }
        }
    }

    private static bool HasTieDestination(Bar bar) =>
        bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Any(note => note.IsTieDestination);

    private void UpdateLongestReach() => longestReach = reachByBar.Length == 0 ? 0 : reachByBar.Max();

    /// <summary>How far a note can reach from its written start in either direction: its sound length plus its timing offset.</summary>
    private static long Reach(RollNote note) => Math.Max(note.SoundTicks, note.RingTicks) + Math.Abs(note.Start - note.WrittenStart);

    private static int CompareByStartThenPitch(RollNote first, RollNote second)
    {
        int byStart = first.Start.CompareTo(second.Start);
        return byStart != 0 ? byStart : first.Pitch.CompareTo(second.Pitch);
    }
}
