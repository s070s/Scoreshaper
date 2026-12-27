using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where a beat is in the song, by 0-based indexes. Indexes (not the beat object) so it survives a command that puts a copy in a beat's place.</summary>
public sealed record BeatPosition(int Track, int Staff, int Bar, int Voice, int Beat)
{
    public static BeatPosition Of(Beat beat)
    {
        var voice = beat.Voice;
        var bar = voice.Bar;
        return new BeatPosition((int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index, (int)voice.Index, (int)beat.Index);
    }
}

/// <summary>One selected element: a whole beat (chord or rest, NoteKey null) or one note of it.</summary>
public sealed record SelectedItem(BeatPosition Position, int? NoteKey)
{
    public bool IsWholeBeat => NoteKey is null;
}

/// <summary>A selection box: every note in these tracks, bars, beats (index in the bar) and strings (alphaTab numbers them from the lowest: 1 = lowest string). All ends included.</summary>
public sealed record SelectionRectangle(int FirstTrack, int LastTrack, int FirstBar, int LastBar, int FirstBeat, int LastBeat, int FirstString, int LastString);

/// <summary>How a filter result joins the current selection.</summary>
public enum SelectionCombine
{
    /// <summary>The result becomes the selection.</summary>
    Replace,

    /// <summary>The result joins the selection.</summary>
    Add,

    /// <summary>The result is taken out of the selection.</summary>
    Subtract,

    /// <summary>Only what is in both stays.</summary>
    Intersect,
}

/// <summary>What a click, a drag or a Select tool does with the old selection: New replaces it, Add joins it, Subtract takes the result out of it.</summary>
public enum SelectionMode
{
    New,
    Add,
    Subtract,
}

/// <summary>The one selection that every editor command and the clipboard use.</summary>
public sealed class Selection
{
    private readonly List<SelectedItem> items = [];

    /// <summary>The mode switch of the toolbar: how clicks, drags and every Select tool join the old selection (<see cref="CombineByMode"/>).</summary>
    public SelectionMode Mode { get; set; }

    /// <summary>The last Invert selection: the notes of its range and what it selected, so inverting that result again gives the first selection back.</summary>
    private sealed record Inversion(List<SelectedItem> Range, List<SelectedItem> Result);

    private Inversion? lastInversion;

    /// <summary>The voice a selection may take while Edit one voice is on (0 = voice 1), null while it is off. Set by <see cref="EditorScreen"/>.</summary>
    public Func<int?> LockedVoice { get; set; } = () => null;

    /// <summary>The place a Shift selection grows from or shrinks toward.</summary>
    public BeatPosition? Anchor { get; private set; }

    // The beat the last extension went to; null when the selection was made another way (SecondEnd then takes its last beat).
    private BeatPosition? secondEnd;

    /// <summary>
    /// The end of the selection away from the anchor, where Shift and an arrow go on: the beat the last extension went to, else the last selected beat in
    /// time. Null when nothing is selected.
    /// </summary>
    public Beat? SecondEnd(Score score)
    {
        if (items.Count == 0)
        {
            return null;
        }

        var kept = secondEnd is null ? null : Find(score, secondEnd);
        return kept ?? InTimeOrder(score).LastOrDefault();
    }

    private IEnumerable<Beat> InTimeOrder(Score score) =>
        items.Select(item => Find(score, item.Position)).OfType<Beat>().OrderBy(TimeOf).ThenBy(TrackOf);

    // Notes picked as a group (a box) have their ends at the first and the last of them in time.
    private void AnchorAtFirstNote(Score score)
    {
        secondEnd = null;
        Anchor = InTimeOrder(score).Select(BeatPosition.Of).FirstOrDefault();
    }

    // The copy of the items that was handed out last; null after a change of the selection, so the next reader gets a new one.
    private IReadOnlyList<SelectedItem>? handedOut;

    /// <summary>The selected items as they are now. The list never changes afterwards, so a command can keep it for a redo.</summary>
    public IReadOnlyList<SelectedItem> Items => handedOut ??= [.. items];

    public bool IsEmpty => items.Count == 0;

    // The last sorted copy and the list it was made from: the toolbar asks for the order many times, also when a whole song is selected.
    private IReadOnlyList<SelectedItem>? sortedFrom;
    private IReadOnlyList<SelectedItem> sorted = [];

    /// <summary>The items in the order of the music, not of the clicks.</summary>
    public IReadOnlyList<SelectedItem> ItemsInMusicOrder
    {
        get
        {
            if (!ReferenceEquals(sortedFrom, Items))
            {
                sortedFrom = Items;
                sorted = [.. items.OrderBy(item => item.Position.Track).ThenBy(item => item.Position.Bar)
                    .ThenBy(item => item.Position.Beat).ThenBy(item => item.Position.Staff).ThenBy(item => item.Position.Voice)];
            }

            return sorted;
        }
    }

    public void Clear()
    {
        handedOut = null;
        items.Clear();
        Anchor = null;
        secondEnd = null;
        lastInversion = null;
    }

    /// <summary>Selects only this chord or rest.</summary>
    public void SelectBeat(Beat beat)
    {
        Clear();
        Add(new SelectedItem(BeatPosition.Of(beat), null));
        Anchor = BeatPosition.Of(beat);
    }

    /// <summary>Selects only this note.</summary>
    public void SelectNote(Note note)
    {
        Clear();
        Add(new SelectedItem(BeatPosition.Of(note.Beat), NoteKey(note)));
        Anchor = BeatPosition.Of(note.Beat);
    }

    /// <summary>
    /// The click on a note head: the first click selects that note only (so Delete takes one note, as by the keys); a click
    /// on the note again selects the whole chord, and a third the note again.
    /// </summary>
    public void ClickNote(Note note)
    {
        var clicked = new SelectedItem(BeatPosition.Of(note.Beat), NoteKey(note));
        if (items.Count == 1 && items[0] == clicked)
        {
            SelectBeat(note.Beat);
            return;
        }

        SelectNote(note);
    }

    /// <summary>
    /// Ctrl click: adds the beat (or one note of it) when it is not selected, takes it out when it is. A note of a chord that is
    /// selected as a whole is taken out of it: the chord's other notes stay selected one by one.
    /// </summary>
    public void Toggle(Beat beat, Note? note = null)
    {
        var item = new SelectedItem(BeatPosition.Of(beat), note is null ? null : NoteKey(note));
        var wholeBeat = item with { NoteKey = null };
        handedOut = null;
        secondEnd = item.Position;
        if (note is not null && items.Contains(wholeBeat))
        {
            // All items of the beat go first, so none of its notes stays or is there twice.
            items.RemoveAll(other => other.Position == item.Position);
            items.AddRange(beat.Notes.Where(other => other != note).Select(other => new SelectedItem(item.Position, NoteKey(other))));
            Anchor = item.Position;
            return;
        }

        if (!items.Remove(item))
        {
            // The whole beat covers its single notes, so they are not kept beside it.
            if (note is null)
            {
                items.RemoveAll(other => other.Position == item.Position);
            }

            items.Add(item);
        }

        Anchor = item.Position;
    }

    /// <summary>The selection box: replaces the selection, or with <paramref name="add"/> (Ctrl) joins it. Selects notes only, rests have no string.</summary>
    public void SelectRectangle(Score score, SelectionRectangle box, bool add = false)
    {
        if (!add)
        {
            Clear();
        }

        var beats = AllBeats(score).Where(beat => IsInside(beat, box));
        foreach (var note in beats.SelectMany(beat => beat.Notes).Where(note => IsStringInside(note, box)))
        {
            Add(new SelectedItem(BeatPosition.Of(note.Beat), NoteKey(note)));
        }

        AnchorAtFirstNote(score);
    }

    /// <summary>These notes only: replaces the selection, or with <paramref name="add"/> (Ctrl) joins it.</summary>
    public void SelectNotes(IEnumerable<Note> notes, bool add = false)
    {
        if (!add)
        {
            Clear();
        }

        Score? score = null;
        foreach (var note in notes)
        {
            score = note.Beat.Voice.Bar.Staff.Track.Score;
            Add(new SelectedItem(BeatPosition.Of(note.Beat), NoteKey(note)));
        }

        if (score is not null)
        {
            AnchorAtFirstNote(score);
        }
    }

    /// <summary>
    /// Joins a filter result (<see cref="NoteFilter.Find"/>) with the selection. Add, Subtract and Intersect compare note by note, so a
    /// selected whole chord becomes one item per note first (a rest stays one whole-beat item). Nothing found leaves the selection
    /// as it was: the result is the sentence that says so ("" when the selection was changed).
    /// </summary>
    public string Combine(Score score, IReadOnlyList<SelectedItem> found, SelectionCombine mode)
    {
        if (found.Count == 0)
        {
            return "Nothing matches, so the selection is unchanged.";
        }

        var foundItems = Atoms(score, found);
        var current = Atoms(score, items);
        var combined = mode switch
        {
            SelectionCombine.Add => current.Union(foundItems),
            SelectionCombine.Subtract => current.Except(foundItems),
            SelectionCombine.Intersect => current.Intersect(foundItems),
            _ => foundItems,
        };

        var anchor = Anchor;
        handedOut = null;
        items.Clear();
        items.AddRange(combined);
        bool anchorKept = anchor is not null && items.Any(item => item.Position == anchor);
        Anchor = anchorKept ? anchor : items.Select(item => item.Position).FirstOrDefault();
        secondEnd = null;
        return "";
    }

    /// <summary>The <see cref="SelectionCombine"/> that the mode switch means: New replaces, Add adds, Subtract subtracts.</summary>
    public SelectionCombine ModeCombine => Mode switch
    {
        SelectionMode.Add => SelectionCombine.Add,
        SelectionMode.Subtract => SelectionCombine.Subtract,
        _ => SelectionCombine.Replace,
    };

    /// <summary>What every Select tool calls: <see cref="Combine"/> in the mode of the switch.</summary>
    public string CombineByMode(Score score, IReadOnlyList<SelectedItem> found) => Combine(score, found, ModeCombine);

    /// <summary>
    /// Invert selection: selects every note of the range that is not selected now, and takes the selected ones out. The range is every beat from the first
    /// to the last selected beat in time, in the tracks from the first to the last selected one (so notes picked by a filter give back the others between
    /// them); with nothing selected it is the whole of <paramref name="activeTrack"/>. Rests are not selected, they are not notes. Whole-beat items count
    /// as all the notes of the beat. Inverting the result of an inversion again uses the same range, so it gives back the first selection (its notes).
    /// Tracks that are not in <paramref name="shownTracks"/> are left out (null takes every track).
    /// "" when the selection changed; when no note is left to select the selection stays and the sentence says why.
    /// </summary>
    public string Invert(Score score, int activeTrack, IReadOnlyList<int>? shownTracks = null)
    {
        var selected = Atoms(score, items);
        var alreadySelected = selected.ToHashSet();
        bool isInvertedResult = lastInversion is not null && alreadySelected.SetEquals(lastInversion.Result);
        var wholeRange = isInvertedResult ? lastInversion!.Range : NotesOfRange(score, selected, activeTrack);
        var range = wholeRange.Where(item => IsShown(item.Position.Track, shownTracks)).ToList();
        var inverted = range.Where(item => !alreadySelected.Contains(item)).ToList();
        if (inverted.Count == 0)
        {
            return selected.Count == 0 ? NoNotesToInvert : EveryNoteSelected;
        }

        lastInversion = new Inversion(range, inverted);
        Restore(inverted, inverted.Select(item => item.Position).FirstOrDefault());
        return "";
    }

    private const string EveryNoteSelected = "Every note of the selected range is selected, so there is nothing to invert. Select some of its notes first.";
    private const string NoNotesToInvert = "The active track has no notes to select.";

    /// <summary>The notes of the beats from the first to the last of the selected items (in time and in tracks); the whole active track when nothing is selected.</summary>
    private List<SelectedItem> NotesOfRange(Score score, List<SelectedItem> selected, int activeTrack)
    {
        var beats = AllBeats(score);
        if (selected.Count == 0)
        {
            beats = beats.Where(beat => TrackOf(beat) == activeTrack);
        }
        else
        {
            var chosen = selected.Select(item => Find(score, item.Position)!).ToList();
            var range = RangeOf(chosen);
            int firstTrack = chosen.Min(TrackOf);
            int lastTrack = chosen.Max(TrackOf);
            int firstBar = chosen.Min(BarOf);
            int lastBar = chosen.Max(BarOf);
            beats = beats.Where(beat => IsBetween(TrackOf(beat), firstTrack, lastTrack) && IsBetween(BarOf(beat), firstBar, lastBar) && range.Holds(TimeOf(beat)));
        }

        return Takeable(beats).SelectMany(beat => beat.Notes).Select(note => new SelectedItem(BeatPosition.Of(note.Beat), NoteKey(note))).ToList();
    }

    /// <summary>
    /// The one rule which voice may be taken: the beats of the active voice. Only when the whole range has none of it they are those of voice 1, which is
    /// the voice drawn in full there. Never decided bar by bar. With Edit one voice off every beat stays.
    /// </summary>
    internal List<Beat> Takeable(IEnumerable<Beat> range)
    {
        var beats = range.ToList();
        if (LockedVoice() is null)
        {
            return beats;
        }

        int voice = TakenVoice(beats);
        return beats.Where(beat => beat.Voice.Index == voice).ToList();
    }

    private int TakenVoice(IEnumerable<Beat> range)
    {
        int active = LockedVoice() ?? 0;
        return range.Any(beat => beat.Voice.Index == active && IsSelectable(beat)) ? active : 0;
    }

    /// <summary>
    /// The matches of a Select tool that may be taken: the range is what the tool searched, the selection or the whole active track.
    /// </summary>
    internal List<SelectedItem> Takeable(Score score, List<SelectedItem> found, bool isSelectionRange, int activeTrack)
    {
        if (LockedVoice() is null)
        {
            return found;
        }

        var range = isSelectionRange
            ? items.Select(item => Find(score, item.Position)).OfType<Beat>()
            : AllBeats(score).Where(beat => TrackOf(beat) == activeTrack);
        int voice = TakenVoice(range);
        return found.Where(item => item.Position.Voice == voice).ToList();
    }

    /// <summary>
    /// The sentence of a Select tool when only notes (or rests) of voices it may not take match; "" otherwise. <paramref name="countMatches"/> runs the
    /// tool's search with the given selection.
    /// </summary>
    internal string OnlyOtherVoicesMatch(Func<Selection, int> countMatches, string noun)
    {
        if (LockedVoice() is not { } voice || countMatches(this) > 0)
        {
            return "";
        }

        var everyVoice = new Selection();
        everyVoice.Restore(Items, Anchor);
        return countMatches(everyVoice) == 0 ? "" : $"No {noun} of voice {voice + 1} matches.";
    }

    /// <summary>Edit one voice was switched on, or the active voice changed while it is on: the items of the other voices leave the selection.</summary>
    public void LetGoOfOtherVoices(Score score)
    {
        if (LockedVoice() is null || items.Count == 0)
        {
            return;
        }

        int voice = TakenVoice(items.Select(item => Find(score, item.Position)).OfType<Beat>());
        lastInversion = null;
        if (items.RemoveAll(item => item.Position.Voice != voice) == 0)
        {
            return;
        }

        handedOut = null;
        secondEnd = null;
        Anchor = items.Any(item => item.Position == Anchor) ? Anchor : items.Select(item => item.Position).FirstOrDefault();
    }

    /// <summary>The items of a saved selection that the selection could hold now: with Edit one voice on, those of one voice only.</summary>
    public IReadOnlyList<SelectedItem> WithinEditedVoice(IReadOnlyList<SelectedItem> saved)
    {
        if (LockedVoice() is not { } active)
        {
            return saved;
        }

        int voice = saved.Any(item => item.Position.Voice == active) ? active : 0;
        return saved.Where(item => item.Position.Voice == voice).ToList();
    }

    /// <summary>Puts a selection saved earlier (<see cref="Items"/> and <see cref="Anchor"/>) back, so a drag can join its growing result to what was selected before it began.</summary>
    public void Restore(IEnumerable<SelectedItem> saved, BeatPosition? anchor)
    {
        handedOut = null;
        items.Clear();
        items.AddRange(saved);
        Anchor = anchor;
        secondEnd = null;
    }

    /// <summary>Whole bars (every beat of every voice and staff) in the given tracks; tracks and bars are 0-based, ends included.</summary>
    public void SelectBars(Score score, int firstTrack, int lastTrack, int firstBar, int lastBar)
    {
        var beats = AllBeats(score).Where(beat =>
            IsBetween(TrackOf(beat), firstTrack, lastTrack) && IsBetween((int)beat.Voice.Bar.Index, firstBar, lastBar));
        SelectWholeBeats(Takeable(beats));
        Anchor = items.Count == 0 ? null : items[0].Position;
    }

    /// <summary>Whole bars as the Select switch says: they replace the selection (New), join it (Add) or leave it (Subtract).</summary>
    public void SelectBarsByMode(Score score, int firstTrack, int lastTrack, int firstBar, int lastBar)
    {
        if (Mode == SelectionMode.New)
        {
            SelectBars(score, firstTrack, lastTrack, firstBar, lastBar);
            return;
        }

        var bars = new Selection { LockedVoice = LockedVoice };
        bars.SelectBars(score, firstTrack, lastTrack, firstBar, lastBar);
        CombineByMode(score, bars.Items);
    }

    /// <summary>A range of beats from one beat to another (either order), across the tracks between them that are shown (null: all).</summary>
    public void SelectRange(Beat anchor, Beat target, IReadOnlyList<int>? shownTracks = null)
    {
        Anchor = BeatPosition.Of(anchor);
        ExtendTo(target, shownTracks);
    }

    /// <summary>Shift click: the range from the anchor to this beat. A target nearer the anchor than before shrinks the range.</summary>
    public void ExtendTo(Beat target, IReadOnlyList<int>? shownTracks = null)
    {
        var score = target.Voice.Bar.Staff.Track.Score;
        var anchorBeat = Anchor is null ? null : Find(score, Anchor);
        var anchor = anchorBeat ?? target;

        var range = RangeOf([anchor, target]);
        var beats = AllBeats(score).Where(beat =>
            IsBetween(TrackOf(beat), TrackOf(anchor), TrackOf(target)) && IsShown(TrackOf(beat), shownTracks)
            && IsBetween(BarOf(beat), BarOf(anchor), BarOf(target)) && range.Holds(TimeOf(beat)));

        var keptAnchor = BeatPosition.Of(anchor);
        SelectWholeBeats(Takeable(beats));
        Anchor = keptAnchor;
        secondEnd = BeatPosition.Of(target);
    }

    public void SelectTrack(Track track)
    {
        SelectWholeBeats(Takeable(AllBeats(track.Score).Where(beat => TrackOf(beat) == track.Index)));
        Anchor = items.Count == 0 ? null : items[0].Position;
    }

    public void SelectSong(Score score)
    {
        SelectWholeBeats(Takeable(AllBeats(score)));
        Anchor = items.Count == 0 ? null : items[0].Position;
    }

    /// <summary>Drops every item whose beat or note is no longer in the song, so the selection shrinks to what is left after a change.</summary>
    public void Refresh(Score score)
    {
        lastInversion = null;
        handedOut = null;
        items.RemoveAll(item => !Exists(score, item));
        if (Anchor is not null && Find(score, Anchor) is null)
        {
            Anchor = null;
        }

        if (secondEnd is not null && Find(score, secondEnd) is null)
        {
            secondEnd = null;
        }
    }

    /// <summary>The items note by note: a whole beat with notes becomes one item per note; a rest or note item stays; items no longer in the song are dropped.</summary>
    internal static List<SelectedItem> Atoms(Score score, IEnumerable<SelectedItem> source)
    {
        var atoms = new List<SelectedItem>();
        // The set tells at once whether an item is in the list already (a search of the list for each item is slow for a whole song).
        var seen = new HashSet<SelectedItem>();
        foreach (var item in source.Where(item => Exists(score, item)))
        {
            var beat = Find(score, item.Position)!;
            bool splitIntoNotes = item.IsWholeBeat && beat.Notes.Count > 0;
            var parts = splitIntoNotes ? beat.Notes.Select(note => new SelectedItem(item.Position, NoteKey(note))) : [item];
            atoms.AddRange(parts.Where(part => seen.Add(part)));
        }

        return atoms;
    }

    private void Add(SelectedItem item)
    {
        if (!items.Contains(item))
        {
            handedOut = null;
            items.Add(item);
        }
    }

    private void SelectWholeBeats(IEnumerable<Beat> beats)
    {
        Clear();
        foreach (var beat in beats.Where(IsSelectable))
        {
            handedOut = null;
            items.Add(new SelectedItem(BeatPosition.Of(beat), null));
        }
    }

    /// <summary>
    /// A Guitar Pro song keeps places for up to four voices in every bar, and a voice with nothing in it is not drawn: its beats are left out of a
    /// selection of whole beats. A bar with nothing in any voice keeps the beat of voice 1, so it can still be selected.
    /// </summary>
    private static bool IsSelectable(Beat beat)
    {
        var voice = beat.Voice;
        if (HasContent(voice))
        {
            return true;
        }

        return voice.Index == 0 && !voice.Bar.Voices.Any(HasContent);
    }

    private static bool HasContent(Voice voice) => voice.Beats.Any(beat => !beat.IsEmpty);

    /// <summary>Which note of a chord: the string number on a stringed staff, else the pitch (a chord has each only once).</summary>
    internal static int NoteKey(Note note) =>
        note.Beat.Voice.Bar.Staff.IsStringed ? (int)note.String : (int)note.RealValue;

    /// <summary>The note of the beat with this <see cref="NoteKey"/>, or null.</summary>
    internal static Note? NoteByKey(Beat beat, int key) => beat.Notes.FirstOrDefault(note => NoteKey(note) == key);

    /// <summary>True when this very beat is in the song: not deleted, not replaced by a new one, its track and bar still there.</summary>
    internal static bool Holds(Score score, Beat beat) => ReferenceEquals(Find(score, BeatPosition.Of(beat)), beat);

    /// <summary>True when this very note is in the song.</summary>
    internal static bool Holds(Score score, Note note) => Holds(score, note.Beat) && note.Beat.Notes.Contains(note);

    private static bool Exists(Score score, SelectedItem item)
    {
        var beat = Find(score, item.Position);
        if (beat is null)
        {
            return false;
        }

        return item.IsWholeBeat || beat.Notes.Any(note => NoteKey(note) == item.NoteKey);
    }

    /// <summary>The beat at the position, or null when the song has no such beat any more.</summary>
    internal static Beat? Find(Score score, BeatPosition position)
    {
        var track = score.Tracks.ElementAtOrDefault(position.Track);
        var staff = track?.Staves.ElementAtOrDefault(position.Staff);
        var bar = staff?.Bars.ElementAtOrDefault(position.Bar);
        var voice = bar?.Voices.ElementAtOrDefault(position.Voice);
        return voice?.Beats.ElementAtOrDefault(position.Beat);
    }

    private static IEnumerable<Beat> AllBeats(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static int TrackOf(Beat beat) => (int)beat.Voice.Bar.Staff.Track.Index;

    /// <summary>
    /// The beat's start in ticks from the song's start (comparable across voices and tracks). A tuplet is counted exactly: alphaTab's own start is a
    /// tick early behind a group of 7, 9, 11 or 13. A grace note stands at the start of the note it leads into.
    /// </summary>
    private static double TimeOf(Beat beat)
    {
        var mainBeat = beat.Voice.Beats.Skip((int)beat.Index).FirstOrDefault(other => other.GraceType == GraceType.None) ?? beat;
        return beat.Voice.Bar.MasterBar.Start + Math.Round(TupletTime.StartInBar(mainBeat));
    }

    // Asked before TimeOf, which walks through the voice: only the beats of the bars between the ends need their time.
    private static int BarOf(Beat beat) => (int)beat.Voice.Bar.Index;

    /// <summary>
    /// The time a range covers: from the first start to the end of its last beat, so the other voices and tracks are taken as long as that beat
    /// sounds. What starts with the last beat always belongs to it (a grace note takes no time).
    /// </summary>
    private sealed record TimeRange(double First, double LastStart, double End)
    {
        private const double HalfTick = 0.5;

        public bool Holds(double time) => time >= First && (time <= LastStart || time < End - HalfTick);
    }

    /// <summary>The range of these beats; of two that start together the longer one is the last.</summary>
    private static TimeRange RangeOf(List<Beat> beats)
    {
        var last = beats.OrderBy(TimeOf).ThenBy(TupletTime.ExactDuration).Last();
        return new TimeRange(beats.Min(TimeOf), TimeOf(last), EndOf(last));
    }

    // Never past the bar line: a bar that is too full would else take the first notes of the next one.
    private static double EndOf(Beat beat)
    {
        var masterBar = beat.Voice.Bar.MasterBar;
        double end = masterBar.Start + TupletTime.StartInBar(beat) + TupletTime.ExactDuration(beat);
        return Math.Min(end, masterBar.Start + masterBar.CalculateDuration());
    }

    private static bool IsShown(int track, IReadOnlyList<int>? shownTracks) => shownTracks is null || shownTracks.Contains(track);

    private static bool IsBetween(int value, int end, int otherEnd) =>
        value >= Math.Min(end, otherEnd) && value <= Math.Max(end, otherEnd);

    private static bool IsInside(Beat beat, SelectionRectangle box) =>
        IsBetween(TrackOf(beat), box.FirstTrack, box.LastTrack)
        && IsBetween((int)beat.Voice.Bar.Index, box.FirstBar, box.LastBar)
        && IsBetween((int)beat.Index, box.FirstBeat, box.LastBeat);

    private static bool IsStringInside(Note note, SelectionRectangle box) =>
        IsBetween(NoteKey(note), box.FirstString, box.LastString);
}
