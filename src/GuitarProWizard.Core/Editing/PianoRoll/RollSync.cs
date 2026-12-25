using AlphaTab.Model;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What <see cref="RollSync.Refresh"/> did to the roll's notes: nothing, only some bars read again, or the whole model built again.</summary>
public enum RollRefreshKind
{
    Unchanged,
    Bars,
    Whole,
}

/// <summary>The result of <see cref="RollSync.Refresh"/>. <paramref name="Bars"/> are the bars read again for <see cref="RollRefreshKind.Bars"/> (the changed ones of the edit).</summary>
public sealed record RollRefresh(RollRefreshKind Kind, IReadOnlyList<int> Bars)
{
    public static RollRefresh Nothing { get; } = new(RollRefreshKind.Unchanged, []);

    /// <summary>True when the notes, the ruler's marks or the bars may have changed, so the App paints the roll again.</summary>
    public bool NeedsPaint => Kind != RollRefreshKind.Unchanged;
}

/// <summary>
/// Bars that a change put into the song or took out of it: <paramref name="Delta"/> bars more (above 0) or fewer (below 0) from bar <paramref name="FirstBar"/> on
/// (0-based). <paramref name="Before"/> and <paramref name="After"/> are the time maps around the change.
/// </summary>
public sealed record RollBarChange(int FirstBar, int Delta, RollTimeMap Before, RollTimeMap After);

/// <summary>
/// Keeps the piano roll in step with the Editor (SS-PR-S1-22, FR-T01 to T20): one place that owns the roll's <see cref="RollModel"/> and says when it must be read
/// again, maps the Editor's selection and the roll's notes to each other (tie chains and chords included), and keeps the selection and the time selection on the same
/// music when bars are inserted or deleted. One instance belongs to one open song (<see cref="EditorScreen"/>); a song that is reloaded gets a new one.
/// <para>
/// Rules:
/// - Every change of the history (an edit, undo, redo, a tool's trial) counts as one change; the model is read again at the next <see cref="Refresh"/>: only the
///   bars of the edit when it is the only change and the bars stand where they stood, else the whole track. A track switch, another staff or voice, and bars that
///   moved (a time signature change, a bar inserted or deleted) read the whole track.
/// - <see cref="Run"/> is the one way the roll (or the score) changes the song: it keeps the changed bars of the edit, and after a bar insert or delete (also by
///   undo and redo) it puts the Editor's selection on the notes it named before, wherever they are now.
/// - The roll's selection is the Editor's selection: a tie chain is one roll note addressed by its first note, so any note of the chain names it, and the score
///   gets every note of the chain.
/// </para>
/// </summary>
public sealed class RollSync : IDisposable
{
    private readonly EditorScreen screen;
    private int staffIndex;
    private int voiceIndex;
    private RollModel? model;
    private readonly RollOtherTracks otherTracks = new();
    private int builtTrack = -1;
    private int builtStaff = -1;
    private int builtVoice = -1;
    private int pendingChanges;
    private IReadOnlyList<int>? changedBars;
    private bool isWholeNeeded = true;
    private RollRefresh owed = RollRefresh.Nothing;

    public RollSync(EditorScreen screen, int staffIndex = 0, int voiceIndex = 0)
    {
        this.screen = screen;
        this.staffIndex = staffIndex;
        this.voiceIndex = voiceIndex;
        screen.History.Changed += CountChange;
        Refresh();
    }

    /// <summary>
    /// The notes of the active track as the roll shows them, always as the song is now; null when the song has no such track or staff. A whole read makes a new
    /// model, so ask for it again after every <see cref="Refresh"/> instead of keeping it.
    /// </summary>
    public RollModel? Model
    {
        get
        {
            CatchUp();
            return model;
        }
    }

    /// <summary>The notes of the other visible tracks, drawn faintly behind the roll's notes (FR-A29); always as the song is now.</summary>
    public RollOtherTracks OtherTracks
    {
        get
        {
            CatchUp();
            return otherTracks;
        }
    }

    public int StaffIndex => FollowsCursorStaff ? screen.Cursor.StaffIndex : staffIndex;

    /// <summary>
    /// The roll edits the staff of the Editor's cursor (BR-GC39): the staff keys and a click in the lower staff switch the roll, and <see cref="SetStaff"/> is
    /// overruled. Off by default, so a keeper that was given a staff keeps it.
    /// </summary>
    public bool FollowsCursorStaff { get; set; }

    /// <summary>
    /// The roll edits the Editor's active voice (SS-ED3-VOICE-LOCK): the voice changes with the cursor's active voice, and <see cref="SetVoice"/> is overruled. Off by
    /// default, so a keeper that was given a voice keeps it.
    /// </summary>
    public bool FollowsActiveVoice { get; set; }

    public int VoiceIndex => FollowsActiveVoice ? screen.Cursor.ActiveVoice : voiceIndex;

    /// <summary>The bar change of the last <see cref="Run"/> (null when that run did not insert or delete bars): the App maps the time selection with <see cref="KeepTimeRange"/>.</summary>
    public RollBarChange? LastBarChange { get; private set; }

    public void Dispose() => screen.History.Changed -= CountChange;

    private void CountChange() => pendingChanges++;

    // ----- Staying in step -----

    /// <summary>Another staff of the track is edited (FR-T19 and the staff choice); the track is read again at the next <see cref="Refresh"/>.</summary>
    public void SetStaff(int newStaff)
    {
        isWholeNeeded |= newStaff != staffIndex;
        staffIndex = newStaff;
    }

    /// <summary>Another voice is edited (the others are drawn faintly); the track is read again at the next <see cref="Refresh"/>.</summary>
    public void SetVoice(int newVoice)
    {
        isWholeNeeded |= newVoice != voiceIndex;
        voiceIndex = newVoice;
    }

    /// <summary>
    /// Runs one change of the song (<c>screen.Apply(command)</c>, <c>screen.Undo</c>, <c>screen.Redo</c>) and keeps what the roll needs from it: the changed
    /// bars of an edit (so one edit reads only its bars), and the selection on the same notes after bars were inserted or deleted.
    /// </summary>
    public EditResult Run(Func<EditResult> change)
    {
        var score = screen.Score;
        var barsBefore = score.MasterBars.ToList();
        var timeBefore = RollTimeMap.From(score);
        var kept = KeptSelection.Capture(score, screen.Selection);
        int changesBefore = pendingChanges;
        LastBarChange = null;

        var result = change();
        if (!result.Success)
        {
            return result;
        }

        bool isOneEdit = pendingChanges - changesBefore == 1;
        changedBars = isOneEdit && result.ChangedBars.Count > 0 ? result.ChangedBars : null;
        LastBarChange = BarChangeOf(barsBefore, score, timeBefore);
        if (LastBarChange is not null)
        {
            kept.Restore(score, screen.Selection);
        }

        return result;
    }

    /// <summary>
    /// Reads the notes again when the song changed since the last read: the roll's track, staff or voice, a history change, or bars that stand elsewhere.
    /// The App paints the roll, the ruler's marks (tempo, time signature, key, repeats) and the dynamics again whenever <see cref="RollRefresh.NeedsPaint"/> is true.
    /// </summary>
    public RollRefresh Refresh()
    {
        var result = Merge(owed, ReadIfStale());
        owed = RollRefresh.Nothing;
        return result;
    }

    /// <summary>
    /// Every question about the model (the selection, the cursor, places) reads it first when it is stale, so an answer is never about the song as it was. What
    /// that read changed is owed to the next <see cref="Refresh"/>, so the App still paints it.
    /// </summary>
    private void CatchUp() => owed = Merge(owed, ReadIfStale());

    private static RollRefresh Merge(RollRefresh first, RollRefresh second)
    {
        if (first.Kind == RollRefreshKind.Unchanged)
        {
            return second;
        }

        if (second.Kind == RollRefreshKind.Unchanged)
        {
            return first;
        }

        bool isWhole = first.Kind == RollRefreshKind.Whole || second.Kind == RollRefreshKind.Whole;
        return isWhole ? new RollRefresh(RollRefreshKind.Whole, []) : new RollRefresh(RollRefreshKind.Bars, [.. first.Bars.Union(second.Bars).Order()]);
    }

    /// <summary>Reads the edited track if it is stale, and brings the faint notes of the other tracks in step with what that read did (and with the shown tracks).</summary>
    private RollRefresh ReadIfStale()
    {
        if (FollowsActiveVoice)
        {
            SetVoice(screen.Cursor.ActiveVoice);
        }

        if (FollowsCursorStaff)
        {
            SetStaff(screen.Cursor.StaffIndex);
        }

        var refresh = ReadEditedTrackIfStale();
        otherTracks.Refresh(screen.Score, screen.ShownTracks, screen.ActiveTrack, staffIndex, refresh);
        return refresh;
    }

    private RollRefresh ReadEditedTrackIfStale()
    {
        var score = screen.Score;
        int track = screen.ActiveTrack;
        bool hasStaff = track >= 0 && track < score.Tracks.Count && staffIndex >= 0 && staffIndex < score.Tracks[track].Staves.Count;
        if (!hasStaff)
        {
            bool hadModel = model is not null;
            model = null;
            builtTrack = -1;
            return hadModel ? new RollRefresh(RollRefreshKind.Whole, []) : RollRefresh.Nothing;
        }

        bool isOtherPlace = model is null || track != builtTrack || staffIndex != builtStaff || voiceIndex != builtVoice;
        bool barsMoved = pendingChanges > 0 && model is not null && !RollTimeMap.From(score).HasSameBars(model.Time);
        if (isWholeNeeded || isOtherPlace || barsMoved || (pendingChanges > 1) || (pendingChanges == 1 && changedBars is null))
        {
            return ReadWhole(score, track);
        }

        if (pendingChanges == 0)
        {
            return RollRefresh.Nothing;
        }

        var bars = changedBars!;
        model!.RebuildBars(score, bars);
        Settle();
        return new RollRefresh(RollRefreshKind.Bars, bars);
    }

    private RollRefresh ReadWhole(Score score, int track)
    {
        model = RollModel.Build(score, track, staffIndex, voiceIndex);
        builtTrack = track;
        builtStaff = staffIndex;
        builtVoice = voiceIndex;
        Settle();
        return new RollRefresh(RollRefreshKind.Whole, []);
    }

    private void Settle()
    {
        pendingChanges = 0;
        changedBars = null;
        isWholeNeeded = false;
    }

    private static RollBarChange? BarChangeOf(List<MasterBar> before, Score score, RollTimeMap timeBefore)
    {
        var after = score.MasterBars;
        int delta = after.Count - before.Count;
        if (delta == 0)
        {
            return null;
        }

        // The bar commands move the same bar objects in and out, so the first bar that is not the same one is where bars came or went.
        int first = 0;
        while (first < before.Count && first < after.Count && ReferenceEquals(before[first], after[first]))
        {
            first++;
        }

        return new RollBarChange(first, delta, timeBefore, RollTimeMap.From(score));
    }

    // ----- Places -----

    /// <summary>The tick where the Editor's cursor is: its bar's start plus the beat's place in the bar (FR-T01); 0 for a song without a roll.</summary>
    public long CursorTick()
    {
        CatchUp();
        if (model is null || model.Time.BarCount == 0)
        {
            return 0;
        }

        var time = model.Time;
        int bar = Math.Clamp(screen.Cursor.Bar, 0, time.BarCount - 1);
        double beatStart = screen.Cursor.CurrentBeat?.DisplayStart ?? 0;
        return time.BarStart(bar) + (long)Math.Round(beatStart);
    }

    /// <summary>The tick the roll scrolls to for a bar of the song strip or Go to bar (FR-T13, FR-T14); a bar outside the song is moved into it.</summary>
    public long TickOfBar(int bar)
    {
        CatchUp();
        return model is null || model.Time.BarCount == 0 ? 0 : model.Time.BarStart(Math.Clamp(bar, 0, model.Time.BarCount - 1));
    }

    /// <summary>Clicking a note in the roll puts the score's cursor on it (FR-T04): its beat, its string on a stringed track, its pitch.</summary>
    public bool PlaceCursorOn(SelectedItem item)
    {
        CatchUp();
        var note = FindNote(item) is null ? null : NoteAtItem(item);
        if (note is null)
        {
            return false;
        }

        PutCursorOn(note);
        return true;
    }

    /// <summary>A click on a faint note of the other staff of the track puts the cursor on it, so the roll changes to that staff. False for a note of another track.</summary>
    public bool ChangeToStaffOf(RollNote faintNote)
    {
        var note = faintNote.Position.Track == screen.ActiveTrack ? NoteAtItem(faintNote.Item) : null;
        if (note is null)
        {
            return false;
        }

        PutCursorOn(note);
        return true;
    }

    /// <summary>
    /// BR-GC21: a new note on a piano with two staves goes to the staff of its hand. When that is not the edited staff, the cursor goes to it (in the bar of
    /// <paramref name="tick"/>), and the roll with it. True when the staff changed.
    /// </summary>
    public bool ChangeToStaffOfHand(int pitch, long tick)
    {
        CatchUp();
        if (model is null || RollHands.StaffOfNewNote(screen.Score.Tracks[model.TrackIndex], pitch) is not { } staff || staff == StaffIndex)
        {
            return false;
        }

        screen.Cursor.GoToBar(model.Time.BarAt(tick), staff: staff);
        return true;
    }

    private void PutCursorOn(Note note)
    {
        // The cursor finds the beat in its active voice, so that voice has to be the note's.
        screen.Cursor.SetVoice((int)note.Beat.Voice.Index + 1);
        screen.Cursor.MoveTo(note.Beat, screen.Cursor.Kind, note.IsStringed ? (int)note.String : null, EditorCursor.SoundOf(note));
    }

    // ----- Selection -----

    /// <summary>
    /// The Editor's selection as the roll's notes (FR-T04, FR-T05): a selected whole beat stands for each note of the beat, a note of a tie chain for the chain's first
    /// note. Items of other tracks and staves are left out. Notes of other voices are in it (the roll draws them faintly); the roll's edits ignore them.
    /// </summary>
    public IReadOnlyList<SelectedItem> RollItems() => RollItems(screen.Selection.Items);

    /// <summary>The roll's notes that these Editor items stand for (see <see cref="RollItems()"/>).</summary>
    public IReadOnlyList<SelectedItem> RollItems(IEnumerable<SelectedItem> items)
    {
        CatchUp();
        var found = new List<SelectedItem>();
        if (model is null)
        {
            return found;
        }

        foreach (var item in items)
        {
            var beat = Selection.Find(screen.Score, item.Position);
            var notes = beat is null ? [] : item.IsWholeBeat ? beat.Notes.ToList() : NoteOf(beat, item) is { } one ? [one] : [];
            foreach (var note in notes)
            {
                var chainFirst = note.IsTieDestination ? SkipRules.FirstOfTie(note) : note;
                var rollNote = model.Find(new SelectedItem(BeatPosition.Of(chainFirst.Beat), Selection.NoteKey(chainFirst)));
                if (rollNote is not null && !found.Contains(rollNote.Item))
                {
                    found.Add(rollNote.Item);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The Editor items for notes the roll selected: each note of a tie chain, so the score shows the whole chain selected (FR-T04). Roll items that are not in
    /// the model are left out.
    /// </summary>
    public IReadOnlyList<SelectedItem> EditorItems(IEnumerable<SelectedItem> rollItems)
    {
        CatchUp();
        var items = new List<SelectedItem>();
        foreach (var rollItem in rollItems)
        {
            var note = FindNote(rollItem) is null ? null : NoteAtItem(rollItem);
            for (var piece = note; piece is not null; piece = piece.TieDestination)
            {
                var item = new SelectedItem(BeatPosition.Of(piece.Beat), Selection.NoteKey(piece));
                if (!items.Contains(item))
                {
                    items.Add(item);
                }
            }
        }

        return items;
    }

    /// <summary>
    /// The roll changes the shared selection (FR-D lines and FR-T04): New replaces it, Add joins it, Subtract takes the notes out (a selected whole chord loses just
    /// those notes). Selecting nothing with New clears it.
    /// </summary>
    public void SelectFromRoll(IReadOnlyList<SelectedItem> rollItems, SelectionMode mode)
    {
        var items = EditorItems(rollItems);
        var selection = screen.Selection;
        if (items.Count == 0)
        {
            if (mode == SelectionMode.New)
            {
                selection.Clear();
            }

            return;
        }

        var combine = mode switch
        {
            SelectionMode.Add => SelectionCombine.Add,
            SelectionMode.Subtract => SelectionCombine.Subtract,
            _ => SelectionCombine.Replace,
        };
        selection.Combine(screen.Score, items, combine);
    }

    /// <summary>
    /// The bars of the roll's staff that the score shows selected (FR-T05): every beat of every voice of the bar is selected as a whole beat (what selecting bars in
    /// the score does).
    /// </summary>
    public IReadOnlySet<int> SelectedBars()
    {
        CatchUp();
        var bars = new HashSet<int>();
        if (model is null)
        {
            return bars;
        }

        var wholeBeats = screen.Selection.Items.Where(item => item.IsWholeBeat).Select(item => item.Position).ToHashSet();
        var staff = screen.Score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        foreach (var bar in staff.Bars)
        {
            var positions = bar.Voices.SelectMany(voice => voice.Beats).Select(BeatPosition.Of).ToList();
            if (positions.Count > 0 && positions.All(wholeBeats.Contains))
            {
                bars.Add((int)bar.Index);
            }
        }

        return bars;
    }

    /// <summary>The notes the Audio add-on was unsure about, as roll notes (FR-L09, the score marks them the same way); empty for a song that was not made from audio.</summary>
    public IReadOnlyList<SelectedItem> UnsureItems()
    {
        if (screen.Review is not { } review)
        {
            return [];
        }

        var items = review.UnsureNotes
            .Select(mark => AudioReview.FindNote(screen.Score, mark))
            .OfType<Note>()
            .Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note)));
        return RollItems(items);
    }

    private RollNote? FindNote(SelectedItem item) => model?.Find(item);

    private static Note? NoteOf(Beat beat, SelectedItem item) => item.NoteKey is { } key ? Selection.NoteByKey(beat, key) : null;

    private Note? NoteAtItem(SelectedItem item)
    {
        var beat = Selection.Find(screen.Score, item.Position);
        return beat is null ? null : NoteOf(beat, item);
    }

    // ----- The time selection -----

    /// <summary>
    /// The roll's time selection after bars were inserted or deleted (SS-PR-S1-22): it stays on the same music. Bars put in before it push it later; bars put in
    /// inside it make it longer; bars put in after it leave it; deleted bars before it pull it earlier; a deleted stretch inside it shortens it; when all of it
    /// is deleted (or it is empty) there is no time selection left (null).
    /// </summary>
    public static RollTimeRange? KeepTimeRange(RollTimeRange? range, RollBarChange change)
    {
        if (range is null)
        {
            return null;
        }

        var normal = range.Normalized();
        if (normal.IsEmpty)
        {
            return null;
        }

        // The end is not part of the range, so the bar it belongs to is the one of the last tick inside.
        long start = change.Delta > 0 ? StartAfterInsert(normal.Start, change) : StartAfterDelete(normal.Start, change);
        long end = change.Delta > 0 ? EndAfterInsert(normal.End, change) : EndAfterDelete(normal.End, change);
        return end > start ? new RollTimeRange(start, end) : null;
    }

    private static long StartAfterInsert(long tick, RollBarChange change)
    {
        int bar = change.Before.BarAt(tick);
        return bar < change.FirstBar ? tick : change.After.BarStart(bar + change.Delta) + (tick - change.Before.BarStart(bar));
    }

    private static long EndAfterInsert(long tick, RollBarChange change)
    {
        int bar = change.Before.BarAt(tick - 1);
        return bar < change.FirstBar ? tick : change.After.BarStart(bar + change.Delta) + (tick - change.Before.BarStart(bar));
    }

    private static long StartAfterDelete(long tick, RollBarChange change)
    {
        int bar = change.Before.BarAt(tick);
        int deleted = -change.Delta;
        if (bar < change.FirstBar)
        {
            return tick;
        }

        return bar < change.FirstBar + deleted
            ? BarStartOrEnd(change.After, change.FirstBar)
            : change.After.BarStart(bar - deleted) + (tick - change.Before.BarStart(bar));
    }

    private static long EndAfterDelete(long tick, RollBarChange change)
    {
        int bar = change.Before.BarAt(tick - 1);
        int deleted = -change.Delta;
        if (bar < change.FirstBar)
        {
            return tick;
        }

        return bar < change.FirstBar + deleted
            ? BarStartOrEnd(change.After, change.FirstBar)
            : change.After.BarStart(bar - deleted) + (tick - change.Before.BarStart(bar));
    }

    private static long BarStartOrEnd(RollTimeMap time, int bar) => bar < time.BarCount ? time.BarStart(bar) : time.SongEnd;

    // ----- The selection through a bar change -----

    /// <summary>
    /// The selected notes and beats as the objects of the song: bar commands move the same bar objects, so after a bar insert or delete each item is found again by
    /// its object. An item whose bar is gone is dropped; one whose object was replaced inside a bar that is still there keeps its old address.
    /// </summary>
    private sealed class KeptSelection(List<(SelectedItem Item, Beat? Beat, Note? Note)> entries, Beat? anchor, BeatPosition? anchorPosition)
    {
        public static KeptSelection Capture(Score score, Selection selection)
        {
            var entries = new List<(SelectedItem, Beat?, Note?)>();
            foreach (var item in selection.Items)
            {
                var beat = Selection.Find(score, item.Position);
                var note = beat is null || item.NoteKey is null ? null : Selection.NoteByKey(beat, item.NoteKey.Value);
                entries.Add((item, beat, note));
            }

            var anchor = selection.Anchor is null ? null : Selection.Find(score, selection.Anchor);
            return new KeptSelection(entries, anchor, selection.Anchor);
        }

        public void Restore(Score score, Selection selection)
        {
            if (entries.Count == 0)
            {
                return;
            }

            var items = new List<SelectedItem>();
            // The set tells at once whether an item is in the list already (a search of the list for each item takes seconds for a whole song).
            var seen = new HashSet<SelectedItem>();
            foreach (var (item, beat, note) in entries)
            {
                var found = Relocated(score, item, beat, note);
                if (found is not null && seen.Add(found))
                {
                    items.Add(found);
                }
            }

            var newAnchor = anchor is not null && IsInSong(score, anchor) ? BeatPosition.Of(anchor) : anchorPosition;
            selection.Restore(items, newAnchor);
            selection.Refresh(score);
        }

        private static SelectedItem? Relocated(Score score, SelectedItem item, Beat? beat, Note? note)
        {
            if (beat is null)
            {
                return item;
            }

            if (IsInSong(score, beat) && (note is null || beat.Notes.Contains(note)))
            {
                return new SelectedItem(BeatPosition.Of(beat), note is null ? null : Selection.NoteKey(note));
            }

            return IsBarInSong(beat.Voice.Bar) ? item : null;
        }

        private static bool IsInSong(Score score, Beat beat) => ReferenceEquals(Selection.Find(score, BeatPosition.Of(beat)), beat);

        private static bool IsBarInSong(Bar bar) =>
            bar.Staff is { } staff && ReferenceEquals(staff.Bars.ElementAtOrDefault((int)bar.Index), bar);
    }
}
