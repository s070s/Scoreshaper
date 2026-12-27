using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Which piece of a note that was cut in several a change makes: the first keeps the slide in and the bend, the last the slide out and the hammer-on.</summary>
public enum NotePiece
{
    First,
    Middle,
    Last,
}

/// <summary>
/// One note the piano roll makes: where it starts and how long it is (ticks, a quarter note is 960), its pitch and, on a stringed track, its string
/// (null = chosen by the fret choice). <paramref name="From"/> names the existing note it comes from (a move, a resize or a copy): its techniques,
/// effects and exact values travel with it; null = a brand-new note. <paramref name="Velocity"/> is the exact MIDI velocity (1-127) it must get;
/// null = a moved or copied note keeps its own, a new note takes the loudness of <see cref="RollChangeCommand.Remembered"/>, else that of a note
/// at the same start, else that of the note before it.
/// <paramref name="Template"/> is a detached note (a clipboard copy, from <see cref="NoteCopies"/>) that gives the same things when the note it comes
/// from is no longer there or is in another song; it wins over <paramref name="From"/> and is copied again at every Apply, so Redo works.
/// <paramref name="TemplatePitch"/> is the pitch the template itself plays (a different <see cref="Pitch"/> moves the note).
/// <paramref name="WrittenStart"/> is where the note is written, when it differs from <paramref name="Start"/> by its own timing offset (a strummed chord):
/// notes with the same written start stay one beat and keep their offsets; null = no offset (the note is written where it sounds). <paramref name="Piece"/> names the part of a cut note
/// this one is (null = the whole note).
/// </summary>
public sealed record RollNoteChange(
    long Start, int WrittenTicks, int SoundTicks, int Pitch, SelectedItem? From = null, int? StringNumber = null, int? Velocity = null,
    Note? Template = null, int? TemplatePitch = null, long? WrittenStart = null, NotePiece? Piece = null)
{
    /// <summary>
    /// True when nobody asked for <see cref="StringNumber"/>: a moved note only kept its own, and gets another one when another note of its beat has
    /// it. False is a string that was chosen (or a note that stays on its place), which is refused when it is taken.
    /// </summary>
    public bool IsStringKept { get; init; }

    /// <summary>True for a joined note: it reaches no further than the notes it replaces, so it may stay held over the notes between them.</summary>
    public bool MayStayHeld { get; init; }

    /// <summary>For a note of a recorded take the tick its key was really let go (not rounded to the grid); null for every other change.</summary>
    public long? PlayedEndTick { get; init; }

    /// <summary>For a joined note, the note it ends as: its slide or hammer-on to the next note is taken (null = that of <see cref="From"/>).</summary>
    public SelectedItem? EndsAs { get; init; }

    /// <summary>For a joined note, what the notes it replaces add to the marks of <see cref="From"/>: their bend, whammy bar and vibrato.</summary>
    internal Func<PlacedNote, PlacedNote>? Reshape { get; init; }

    /// <summary>What a pasted note brings along besides its <see cref="Template"/>: its tied pieces, the marks of its beat and where it was copied from.</summary>
    internal IReadOnlyList<ChainPiece>? Pieces { get; init; }

    internal BeatEffects? BeatEffects { get; init; }

    internal CopySource? CopiedFrom { get; init; }

    /// <summary>The tuplet group a pasted note brings along.</summary>
    internal TupletCell? Cell { get; init; }

    /// <summary>For a part of a cut note, how many ticks after the note's start it begins: its curve is the old one from there on.</summary>
    internal int CurveFrom { get; init; }
}

/// <summary>
/// Any time edit of the piano roll as one undo step: it removes the notes in <paramref name="removals"/> (a tie chain is addressed by its first
/// note) and adds the notes in <paramref name="additions"/> to one voice, and <see cref="VoiceLayout"/> writes the bars again. A move lists the note
/// in both; a copy lists it in additions only. A refused change (a tuplet or grace note in the bars, a pitch outside 0-127, a note no string can play,
/// a full bar) leaves the song as it was. No Beat or Note is kept between Apply and Undo, so Redo (Apply again) works.
/// <paramref name="gridStepTicks"/> and <paramref name="tripletGrid"/> tell <see cref="VoiceLayout"/> the grid the notes were placed on: on a tuplet
/// grid (3:2, 5:4, any n:m) a stretch filled on that grid, even by one note of a tuplet length, is written as a tuplet group with rests in its other places
/// (BR-GB5). The default (0, no tuplet) writes no tuplet.
/// With <paramref name="addsBarsAtEnd"/> (drawing a note, FR-A21) a note that ends after the last bar first adds the empty bars it needs at the end of
/// every track (same time signature as the last bar); they are part of the same undo step, so Undo removes the note and the bars together.
/// </summary>
public sealed class RollChangeCommand(
    int trackIndex, int staffIndex, int voiceIndex,
    IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions, string description,
    int gridStepTicks = 0, GridTuplet tripletGrid = default, bool addsBarsAtEnd = false) : IRollEditCommand
{
    // Velocity chooses the loudness mark of a new beat, so it is without the steps of a ghost note or accent (NoteFilter.VelocityOf).
    private sealed record Plan(PlacedNote Note, int? Velocity);

    private InsertBarsCommand? addedBars;
    private List<(Bar Bar, Voice Voice)> addedVoicePlaces = [];
    private BeatSnapshot? snapshot;
    private readonly WrittenRepeats repeats = new();
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];
    private List<SelectedItem> placed = [];
    private List<BarredMove> barredMoves = [];

    /// <summary>Every moved or copied note of a stringed track, for its left-hand finger.</summary>
    private List<BarredMove> handMoves = [];

    /// <summary>A moved note of a beat with a barre line: the plan that writes it and the note as it was.</summary>
    private sealed record BarredMove(int Plan, PlacedNote Source);

    public string Description => description;

    /// <summary>The loudness of the last note the person touched in the roll, for the brand-new notes; the Editor sets it before the change runs.</summary>
    public RememberedLoudness? Remembered { get; set; }

    internal int TrackIndex => trackIndex;

    internal int VoiceIndex => voiceIndex;

    /// <summary>
    /// How many of the additions, counted from the first, are the tool's own; the rest are neighbours that were only shortened and are not listed in
    /// <see cref="Placed"/>. Null = all of them.
    /// </summary>
    internal int? OwnAdditions { get; init; }

    /// <summary>The tuplet groups the change makes wherever they start in their bar (Chop notes in 3, 6 or 12 parts).</summary>
    internal IReadOnlyList<TupletCell> AskedCells { get; set; } = [];

    /// <summary>The notes the command adds, in the order given.</summary>
    public IReadOnlyList<RollNoteChange> Additions => additions;

    /// <summary>The grid step the notes were placed on, in ticks (0 = none), and its tuplet (none for a straight step).</summary>
    public int GridStepTicks => gridStepTicks;

    public GridTuplet TripletGrid => tripletGrid;

    /// <summary>Valid after Apply: the selection items of the notes the command made or moved, in the order of the additions.</summary>
    public IReadOnlyList<SelectedItem> Placed => placed;

    /// <summary>
    /// Valid after Apply: "" or a one-line note that techniques were dropped because they no longer lead to a note on their string (FR-Q33, BR-GB46);
    /// the App shows it on the status line next to the done edit.
    /// </summary>
    public string Notice { get; private set; } = "";

    public EditResult Apply(Score score)
    {
        addedBars = null;
        int barsBefore = score.MasterBars.Count;
        var growth = AddMissingBars(score);
        if (growth is not null)
        {
            return growth;
        }

        var result = ApplyNotes(score);
        if (!result.Success)
        {
            RemoveVoicePlaces();
            repeats.Undo();
            RemoveAddedBars(score);
            return result;
        }

        Notice = string.Join(" ", new[] { repeats.Message, Notice }.Where(text => text.Length > 0));
        var newBars = Enumerable.Range(barsBefore, score.MasterBars.Count - barsBefore);
        return EditResult.Done([.. result.ChangedBars.Union(newBars).Union(repeats.Bars).Order()]);
    }

    public void Undo(Score score)
    {
        UndoNotes(score);
        RemoveVoicePlaces();
        repeats.Undo();
        RemoveAddedBars(score);
    }

    // ----- The voice the notes go into -----

    /// <summary>
    /// A track with one voice has no place for voice 2, 3 or 4: every bar of the staff gets the empty places (alphaTab wants the same number in
    /// each), and only the bars that get a note are written (R6-G13-001).
    /// </summary>
    private void AddVoicePlaces(Staff staff)
    {
        if (staff.Bars.All(bar => bar.Voices.Count > voiceIndex))
        {
            return;
        }

        addedVoicePlaces = AddVoiceCommand.PadToSameCount(staff, new IdSource(staff.Track.Score), voiceIndex + 1);
        AddVoiceCommand.Finish(addedVoicePlaces.Select(added => added.Bar).Distinct().ToList());
    }

    private void RemoveVoicePlaces()
    {
        foreach (var (bar, voice) in addedVoicePlaces)
        {
            bar.Voices.Remove(voice);
        }

        AddVoiceCommand.Finish(addedVoicePlaces.Select(added => added.Bar).Distinct().ToList());
        addedVoicePlaces = [];
    }

    // ----- Bars at the end of the song -----

    /// <summary>Adds the empty bars the new notes need after the last bar; null = done or none needed, else the refusal.</summary>
    private EditResult? AddMissingBars(Score score)
    {
        int missingBars = BarsMissing(RollTimeMap.From(score));
        if (missingBars == 0)
        {
            return null;
        }

        var insert = new InsertBarsCommand(score.MasterBars.Count, missingBars);
        var inserted = insert.Apply(score);
        if (!inserted.Success)
        {
            return inserted;
        }

        addedBars = insert;
        return null;
    }

    /// <summary>How many bars of the last bar's length the song needs so the added notes end inside it (0 unless this command adds bars).</summary>
    private int BarsMissing(RollTimeMap time)
    {
        if (!addsBarsAtEnd || time.BarCount == 0 || additions.Count == 0)
        {
            return 0;
        }

        long latestEnd = additions.Max(change => change.Start + Math.Max(Math.Max(change.WrittenTicks, change.SoundTicks), 1));
        long overTicks = latestEnd - time.SongEnd;
        long lastBarTicks = time.BarEnd(time.BarCount - 1) - time.BarStart(time.BarCount - 1);
        if (overTicks <= 0 || lastBarTicks <= 0)
        {
            return 0;
        }

        return (int)((overTicks + lastBarTicks - 1) / lastBarTicks);
    }

    private void RemoveAddedBars(Score score)
    {
        addedBars?.Undo(score);
        addedBars = null;
    }

    // ----- Notes -----

    private EditResult ApplyNotes(Score score)
    {
        snapshot = null;
        addedVoicePlaces = [];
        placed = [];
        Notice = "";
        var staff = score.Tracks.ElementAtOrDefault(trackIndex)?.Staves.ElementAtOrDefault(staffIndex);
        if (staff is null || voiceIndex < 0 || voiceIndex >= AddVoiceCommand.MostVoices)
        {
            return EditResult.Refused("There is no such track or voice in this song.");
        }

        if (removals.Count == 0 && additions.Count == 0)
        {
            return EditResult.Refused("There is no note to change.");
        }

        // Before anything reads the bars: a bar with a percent sign gets the notes it plays, and the change goes among them.
        repeats.Write(TouchedBars(staff, RollTimeMap.From(score)).Select(index => staff.Bars[index]));
        AddVoicePlaces(staff);
        var (firstBar, lastBar) = BarRange(staff, RollTimeMap.From(score));
        var layout = VoiceLayout.Read(score, trackIndex, staffIndex, voiceIndex, firstBar, lastBar);
        layout.GridStepTicks = gridStepTicks;
        layout.TripletGrid = tripletGrid;
        layout.AskedCells = AskedCells;
        string problem = ChangeNotes(staff, RollTimeMap.From(score), layout, out var plans, out var keptPlaces);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var voices = Enumerable.Range(layout.FirstBar, layout.LastBar - layout.FirstBar + 1)
            .Select(index => staff.Bars[index].Voices.ElementAtOrDefault(voiceIndex)).OfType<Voice>().ToList();
        layout.KeptPlaces = keptPlaces;
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = voices.Select(voice => voice.Bar).ToList();

        var written = layout.Write(score);
        if (!written.Success)
        {
            snapshot = null;
            return EditResult.Refused(written.Problem);
        }

        var items = SetPlacedAndDynamics(score, plans, written, keptPlaces);
        TakeLoudnessOverTies(voices, written.ChangedBars, keptPlaces);
        int looseJoins = staff.IsStringed ? TakeOffLooseJoins(score, plans, items) : 0;
        var barsWithoutBarre = MoveBarreLines(score, items);
        int fingersLost = TakeOffFingers(score, items);
        BarRules.Finish(bars);
        // The bars beside the written ones are read for ties only, so an old fault in one of them is no reason to refuse.
        problem = BarRules.Check(bars.Where(bar => written.ChangedBars.Contains((int)bar.Index)), before: snapshot.Faults);
        if (problem.Length > 0)
        {
            UndoNotes(score);
            snapshot = null;
            placed = [];
            return EditResult.Refused(problem);
        }

        string joins = LooseJoins.Sentence(layout.DroppedJoins + looseJoins);
        Notice = string.Join(" ", new[] { joins, layout.Notice, BarreLine.Sentence(barsWithoutBarre, fingersLost) }.Where(text => text.Length > 0));
        NoteCommand.RefreshBars(bars);
        return EditResult.Done(written.ChangedBars);
    }

    private void UndoNotes(Score score)
    {
        if (snapshot is null)
        {
            return;
        }

        // The command may have made more or fewer beats in a voice: bring the counts back, then put every saved beat in its place.
        foreach (var (voice, beatCount) in voiceSizes)
        {
            while (voice.Beats.Count > beatCount)
            {
                voice.Beats.RemoveAt(voice.Beats.Count - 1);
            }

            while (voice.Beats.Count < beatCount)
            {
                voice.Beats.Add(new Beat());
            }
        }

        snapshot.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    // ----- Bars -----

    /// <summary>The bars of every removal and every addition (start to end), one more on each side so chains and notes crossing an edge are inside.</summary>
    private (int First, int Last) BarRange(Staff staff, RollTimeMap time)
    {
        var inSong = TouchedBars(staff, time);
        return (Math.Max(inSong.Min() - 1, 0), Math.Min(inSong.Max() + 1, staff.Bars.Count - 1));
    }

    /// <summary>The bars of the staff that notes are taken from or written into.</summary>
    private List<int> TouchedBars(Staff staff, RollTimeMap time)
    {
        var touched = removals.Select(item => item.Position.Bar).ToList();
        foreach (var change in additions)
        {
            long end = change.Start + Math.Max(Math.Max(change.WrittenTicks, change.SoundTicks), 1);
            touched.Add(time.BarAt(change.Start));
            touched.Add(time.BarAt(end - 1));
            if (change.From is not null)
            {
                touched.Add(change.From.Position.Bar);
            }
        }

        return touched.Select(bar => Math.Clamp(bar, 0, staff.Bars.Count - 1)).Distinct().ToList();
    }

    /// <summary>
    /// The written starts where a beat keeps its own loudness, because a note stays there: a note the change does not take, or a changed note that
    /// is written back where it was (a new pitch, string or length). A beat a note only leaves has no loudness of its own any more (R6-U07-001).
    /// </summary>
    private static HashSet<long> KeptPlaces(List<PlacedNote> staying, List<PlacedNote?> sources, List<PlacedNote> added)
    {
        var writtenBack = added.Where((note, index) => sources[index]?.WrittenStart == note.WrittenStart);
        var places = new HashSet<long>();
        foreach (long start in staying.Concat(writtenBack).Select(note => note.WrittenStart))
        {
            // A note read off the 64th grid is written on the nearest line of it.
            places.Add(start);
            places.Add((long)Math.Round(start / (double)LayoutPlanner.GridTicks, MidpointRounding.AwayFromZero) * LayoutPlanner.GridTicks);
        }

        return places;
    }

    // ----- Notes -----

    /// <summary>Removes and adds the notes in the layout. "" or the refusal sentence.</summary>
    private string ChangeNotes(Staff staff, RollTimeMap time, VoiceLayout layout, out List<Plan> plans, out HashSet<long> keptPlaces)
    {
        plans = [];
        keptPlaces = [];
        var badVelocity = additions.FirstOrDefault(change => change.Velocity is < NotePerformance.MinVelocity or > NotePerformance.MaxVelocity);
        if (badVelocity is not null)
        {
            return $"{NotePerformance.VelocityWords} {badVelocity.Velocity} is not.";
        }

        var removed = new List<PlacedNote>();
        // A second removal of an item takes the next of its equal notes.
        var gone = new HashSet<PlacedNote>(ReferenceEqualityComparer.Instance);
        foreach (var item in removals)
        {
            var note = layout.NoteOf(item, gone);
            if (note is null)
            {
                return $"There is no note to remove in bar {item.Position.Bar + 1}.";
            }

            removed.Add(note);
            gone.Add(note);
        }

        var sources = new List<PlacedNote?>();
        // Looked up now: the notes are taken out of the layout below.
        var endNotes = additions.Select(change => change.EndsAs is null ? null : layout.NoteOf(change.EndsAs)).ToList();
        var takenFrom = new HashSet<PlacedNote>(ReferenceEqualityComparer.Instance);
        foreach (var change in additions)
        {
            var takeFrom = change.Template is null ? change.From : null;
            var source = takeFrom is null ? null : layout.NoteOf(takeFrom, takenFrom);
            if (takeFrom is not null && source is null)
            {
                return $"There is no note to take from in bar {takeFrom.Position.Bar + 1}.";
            }

            sources.Add(source);
            if (source is not null)
            {
                takenFrom.Add(source);
            }
        }

        var notesAsRead = layout.Notes.ToList();
        barredMoves = BarredBeatsTaken(sources, notesAsRead);
        handMoves = [.. sources.Select((source, index) => (source, index))
            .Where(entry => entry.source is { StringNumber: not null, Template.IsDead: false }).Select(entry => new BarredMove(entry.index, entry.source!))];
        removed.ForEach(note => layout.Notes.Remove(note));
        for (int index = 0; index < additions.Count; index++)
        {
            var plan = PlanAddition(staff, additions[index], sources[index], layout.Notes, Remembered);
            if (endNotes[index] is { } end)
            {
                TakeEndMarks(plan.Note.Template, end.Template);
            }

            plans.Add(plan);
        }

        var moved = LeaveBarreLines(plans.Select(plan => plan.Note).ToList(), sources, notesAsRead, layout.Notes);
        RollTupletMoves.Apply(moved, notesAsRead, time, gridStepTicks, tripletGrid);
        plans = plans.Select((plan, index) => plan with { Note = moved[index] }).ToList();
        keptPlaces = KeptPlaces(layout.Notes, sources, moved);
        layout.Notes.AddRange(plans.Select(plan => plan.Note));
        return "";
    }

    /// <summary>
    /// A barre line belongs to the hand on its beat: a moved or copied note takes it along only when its whole beat goes, or when it lands where no
    /// other note is. <paramref name="staying"/> are the notes the change does not remove.
    /// </summary>
    private static List<PlacedNote> LeaveBarreLines(List<PlacedNote> added, List<PlacedNote?> sources, List<PlacedNote> notesAsRead, List<PlacedNote> staying)
    {
        var taken = sources.OfType<PlacedNote>().ToHashSet();
        var partlyTaken = notesAsRead.Where(note => !taken.Contains(note)).Select(note => note.WrittenStart).ToHashSet();
        var occupied = staying.Select(note => note.WrittenStart).ToHashSet();
        return added.Select((note, index) =>
        {
            var source = sources[index];
            bool leavesIt = source is not null && partlyTaken.Contains(source.WrittenStart) && occupied.Contains(note.WrittenStart);
            return leavesIt ? WithoutBarre(note) : note;
        }).ToList();
    }

    /// <summary>
    /// The moved notes of beats with a barre line whose fretted notes are all removed and written again. A copy leaves the old notes where they are,
    /// and a dead note names no fret.
    /// </summary>
    private List<BarredMove> BarredBeatsTaken(List<PlacedNote?> sources, List<PlacedNote> notesAsRead)
    {
        var removedItems = removals.ToHashSet();
        var moves = new List<BarredMove>();
        for (int index = 0; index < additions.Count; index++)
        {
            bool isMoved = additions[index].From is { } from && removedItems.Contains(from);
            if (isMoved && sources[index] is { IsGrace: false, StringNumber: not null, Template.IsDead: false, BeatEffects.HasBarre: true } source)
            {
                moves.Add(new BarredMove(index, source));
            }
        }

        var moved = moves.Select(move => move.Source).ToHashSet();
        var partlyMoved = notesAsRead.Where(note => !note.IsGrace && !note.Template.IsDead && !moved.Contains(note)).Select(note => note.WrittenStart).ToHashSet();
        return moves.Where(move => !partlyMoved.Contains(move.Source.WrittenStart)).ToList();
    }

    /// <summary>The note without the barre line of its beat; the same note when it has none.</summary>
    private static PlacedNote WithoutBarre(PlacedNote note) => note.BeatEffects is not { HasBarre: true }
        ? note
        : note with
        {
            BeatEffects = note.BeatEffects.WithoutBarre(),
            Pieces = note.Pieces?.Select(piece => piece with { Effects = piece.Effects.WithoutBarre() }).ToList(),
        };

    /// <summary>The placed note of an addition, and the velocity its beat's dynamic follows (null = leave the beat as it is).</summary>
    private static Plan PlanAddition(Staff staff, RollNoteChange change, PlacedNote? source, List<PlacedNote> notesNow, RememberedLoudness? touched)
    {
        if (change.Template is not null)
        {
            return PlanFromTemplate(staff, change);
        }

        if (source is not null)
        {
            // A moved note keeps its string when its pitch stays, else the fret choice picks one (unless the caller names a string).
            int? stringNumber = change.StringNumber ?? (change.Pitch == source.Pitch ? source.StringNumber : null);
            var copy = source with
            {
                Start = change.Start,
                WrittenTicks = change.WrittenTicks,
                SoundTicks = change.SoundTicks,
                Pitch = change.Pitch,
                StringNumber = stringNumber,
                // A copy that names no string keeps that of the note it comes from, which nobody chose for the new place.
                IsStringKept = change.StringNumber is null ? stringNumber is not null : change.IsStringKept,
                OffsetTicks = OffsetOf(change),
                Pieces = change.Piece is null ? source.Pieces : null,
                Template = NoteCopies.Clone(source.Template),
                Source = change.Piece is null && change.Velocity is null ? source : null,
                MayStayHeld = change.MayStayHeld,
            };
            if (change.Piece is { } piece)
            {
                NoteCopies.KeepPartOnly(copy.Template, piece == NotePiece.First, piece == NotePiece.Last);
            }

            CutCurve(copy.Template, source, change);
            if (change.Velocity is { } exact)
            {
                SetExactVelocity(copy.Template, exact);
            }

            return new Plan(change.Reshape?.Invoke(copy) ?? copy, change.Velocity ?? NoteFilter.VelocityOf(source.Template));
        }

        var fresh = new PlacedNote(change.Start, change.WrittenTicks, change.SoundTicks, change.Pitch, change.StringNumber, new Note())
        {
            OffsetTicks = OffsetOf(change),
            PlayedEnd = change.PlayedEndTick,
        };
        if (change.Velocity is { } given)
        {
            SetExactVelocity(fresh.Template, given);
            return new Plan(fresh, given);
        }

        // A new note sounds like the note the person touched last: an exact velocity travels, a dynamic alone is followed by the new beat's dynamic.
        if (touched is not null)
        {
            if (touched.IsExact)
            {
                SetExactVelocity(fresh.Template, touched.Velocity);
            }

            return new Plan(fresh, touched.Velocity);
        }

        // Nothing was touched yet: like a note that starts with it, else like the note written before it.
        var model = notesNow.Where(note => note.Start <= change.Start).OrderByDescending(note => note.Start).ThenBy(note => note.Pitch).FirstOrDefault();
        if (model is null)
        {
            return new Plan(fresh, null);
        }

        if (NotePerformances.Get(model.Template)?.Velocity is { } modelExact)
        {
            SetExactVelocity(fresh.Template, modelExact);
        }

        return new Plan(fresh, NoteFilter.VelocityOf(model.Template));
    }

    private static void TakeEndMarks(Note template, Note end)
    {
        template.SlideOutType = end.SlideOutType;
        template.IsHammerPullOrigin = end.IsHammerPullOrigin;
    }

    /// <summary>A note that got shorter, or is a later part of a cut note, keeps the part of its curve and bend that falls inside it.</summary>
    private static void CutCurve(Note template, PlacedNote source, RollNoteChange change)
    {
        if (change.CurveFrom == 0 && change.SoundTicks >= source.SoundTicks)
        {
            return;
        }

        if (NotePerformances.Get(template) is { PitchWheel: { } curve } values)
        {
            NotePerformances.Set(template, values with { PitchWheel = RollCurves.Part(curve, change.CurveFrom, change.SoundTicks) });
        }

        // The bend of a tied note is on its first part, so it was drawn over that part and holds its last height after it.
        long bendTicks = source.Pieces is { Count: > 1 } parts ? parts[1].RelativeStart : source.SoundTicks;
        RollCurves.CutBend(template, change.SoundTicks, (int)bendTicks, change.CurveFrom);
    }

    /// <summary>A note made from a detached template (a pasted clipboard note): a fresh copy of it, with the velocity the template carries.</summary>
    private static Plan PlanFromTemplate(Staff staff, RollNoteChange change)
    {
        var copy = NoteCopies.Clone(change.Template!);
        var pieces = change.Pieces;
        bool isMutedOnStrings = copy.IsDead && staff.IsStringed && change.StringNumber is null;
        var muted = isMutedOnStrings ? MutedPlace(staff, copy, change) : null;
        var stringNumber = muted?.String ?? change.StringNumber ?? StringKept(staff, copy, change);
        if (change.StringNumber is null && stringNumber is { } kept && kept != (int)copy.String)
        {
            // The same string under another number: renumbered, so the note does not count as moved and keeps its harmonic.
            pieces = OnString(pieces, kept);
            copy.String = kept;
        }

        var note = new PlacedNote(change.Start, change.WrittenTicks, change.SoundTicks, muted?.Pitch ?? change.Pitch, stringNumber, copy)
        {
            TemplatePitch = change.TemplatePitch,
            OffsetTicks = OffsetOf(change),
            IsPasted = true,
            IsStringKept = change.StringNumber is null && stringNumber is not null,
            Pieces = pieces,
            BeatEffects = change.BeatEffects,
            CopiedFrom = change.CopiedFrom,
            Cell = change.Cell,
        };
        if (change.Velocity is { } exact)
        {
            SetExactVelocity(copy, exact);
        }

        return new Plan(note, change.Velocity ?? NoteFilter.VelocityOf(copy));
    }

    /// <summary>
    /// Where a pasted muted note goes (it has no pitch): the string with the same open pitch, else the string at the same place counted from the highest
    /// one, on the nearest fret that exists. Null when this staff has no such string (the fret choice picks one).
    /// </summary>
    private static (int String, int Pitch)? MutedPlace(Staff staff, Note template, RollNoteChange change)
    {
        if (StaffPitch.StringWithFret(staff, (int)template.String, change.Pitch, (int)template.Fret) is { } same)
        {
            return (same, change.Pitch);
        }

        // A note from a track without strings has no place to keep.
        if ((int)template.String < 1 || change.CopiedFrom?.Source?.Beat.Voice.Bar.Staff is not { IsStringed: true } source)
        {
            return null;
        }

        int place = (int)template.String + staff.Tuning.Count - source.Tuning.Count;
        if (place < 1 || place > staff.Tuning.Count)
        {
            return null;
        }

        int fret = Math.Clamp(StaffPitch.FretFor(staff, place, change.Pitch), 0, BarRules.HighestFret(staff));
        return (place, StaffPitch.OpenPitch(staff, place) + fret - (int)staff.TranspositionPitch);
    }

    /// <summary>
    /// The template's own string when the pitch stays and the template sounds it from the same fret of that string of this staff; else null (the fret
    /// choice picks one).
    /// </summary>
    private static int? StringKept(Staff staff, Note template, RollNoteChange change) =>
        change.TemplatePitch == change.Pitch ? StaffPitch.StringWithFret(staff, (int)template.String, change.Pitch, PlainFretOf(template)) : null;

    // Copies of the pieces: the ones of the clipboard are pasted into several tracks.
    private static List<ChainPiece>? OnString(IReadOnlyList<ChainPiece>? pieces, int stringNumber) =>
        pieces?.Select(piece =>
        {
            var template = NoteCopies.Clone(piece.Template);
            template.String = stringNumber;
            return piece with { Template = template };
        }).ToList();

    /// <summary>The fret a plain note would need to sound like this one: a harmonic sounds above its fret, a natural one above the open string.</summary>
    private static int PlainFretOf(Note note)
    {
        if (note.HarmonicType == HarmonicType.None)
        {
            return (int)note.Fret;
        }

        int above = HarmonicPitches.Above(note.HarmonicValue);
        return note.HarmonicType == HarmonicType.Natural ? above : (int)note.Fret + above;
    }

    /// <summary>The note's own timing offset: how far its start is after the written start the caller names (0 when none is named).</summary>
    private static int OffsetOf(RollNoteChange change) => change.WrittenStart is { } written ? (int)(change.Start - written) : 0;

    private static void SetExactVelocity(Note template, int velocity) =>
        NotePerformances.Set(template, (NotePerformances.Get(template) ?? new NotePerformance()) with { Velocity = velocity });

    // ----- After the write -----

    /// <summary>
    /// Names the written notes in <see cref="Placed"/> and gives a beat where no note stayed the loudness of the notes that moved there.
    /// </summary>
    private SelectedItem?[] SetPlacedAndDynamics(Score score, List<Plan> plans, LayoutWriteResult written, HashSet<long> keptPlaces)
    {
        var items = new SelectedItem?[plans.Count];

        // The first plan of each template note, found at once (a search of the plans for each written note is slow for a whole song).
        var planIndexes = new Dictionary<Note, int>(ReferenceEqualityComparer.Instance);
        for (int planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            planIndexes.TryAdd(plans[planIndex].Note.Template, planIndex);
        }

        var arriving = new Dictionary<Beat, List<Plan>>(ReferenceEqualityComparer.Instance);
        var firstNotes = new List<Note>();
        foreach (var result in written.Placed)
        {
            if (!planIndexes.TryGetValue(result.Note.Template, out int index))
            {
                continue;
            }

            items[index] = new SelectedItem(result.Position, result.NoteKey);
            if (Selection.Find(score, result.Position) is not { } beat)
            {
                continue;
            }

            if (Selection.NoteByKey(beat, result.NoteKey) is { } first)
            {
                firstNotes.Add(first);
            }

            // The exact start: alphaTab's own is a tick or two early after a group of 7, 9, 11 or 13.
            if (plans[index].Velocity is null || keptPlaces.Contains(NoteCopies.StartOf(beat)))
            {
                continue;
            }

            if (!arriving.TryGetValue(beat, out var there))
            {
                there = [];
                arriving.Add(beat, there);
            }

            there.Add(plans[index]);
        }

        foreach (var (beat, there) in arriving)
        {
            SetDynamics(beat, NotePerformanceRounding.NearestDynamics(LoudestOf(there)));
        }

        // After every beat has its loudness, so a tie takes the final one of its first beat.
        firstNotes.ForEach(GiveTiedPiecesTheDynamic);

        placed = [.. items.Take(OwnAdditions ?? items.Length).OfType<SelectedItem>()];
        return items;
    }

    /// <summary>
    /// The velocity a beat's loudness follows: the loudest of the notes that have only a loudness mark, else (each has an exact velocity) the
    /// loudest exact one (R12-N11-001).
    /// </summary>
    private static int LoudestOf(List<Plan> arriving)
    {
        var marked = arriving.Where(plan => NotePerformances.Get(plan.Note.Template)?.Velocity is null).ToList();
        return (marked.Count > 0 ? marked : arriving).Max(plan => plan.Velocity!.Value);
    }

    // ----- Hammer-ons and slides -----

    /// <summary>A pasted hammer-on or slide whose second note was pasted too must lead to that copy; returns how many marks were taken off.</summary>
    private static int TakeOffLooseJoins(Score score, List<Plan> plans, SelectedItem?[] items)
    {
        // A note that is pasted several times (Duplicate into time) joins the copy that comes next.
        var copies = Enumerable.Range(0, plans.Count).Where(index => plans[index].Note.CopiedFrom?.Source is not null)
            .ToLookup(index => plans[index].Note.CopiedFrom!.Source!);
        var joins = new List<(Note From, Note To)>();
        for (int index = 0; index < plans.Count; index++)
        {
            var leadsTo = plans[index].Note.CopiedFrom?.LeadsTo;
            if (leadsTo is null)
            {
                continue;
            }

            long start = plans[index].Note.Start;
            var later = copies[leadsTo].Where(other => plans[other].Note.Start > start).OrderBy(other => plans[other].Note.Start).Take(1);
            foreach (int other in later)
            {
                if (WrittenNote(score, items[index]) is { } from && WrittenNote(score, items[other]) is { } to)
                {
                    joins.Add((SkipRules.TieOf(from)[^1], to));
                }
            }
        }

        return LooseJoins.TakeOff(joins);
    }

    // ----- Barre lines -----

    /// <summary>
    /// When every note of a barred beat changed its string or fret, the barre line goes by the rule of <see cref="BarreLine.Follow"/>; with only some
    /// changed it stays as it is, as with Raise and Lower. Returns the numbers (from 1) of the bars where the line was taken off.
    /// </summary>
    private List<int> MoveBarreLines(Score score, SelectedItem?[] items)
    {
        var places = new List<(Beat Beat, Note Note, int String, int Fret)>();
        foreach (var oldBeat in barredMoves.GroupBy(move => move.Source.WrittenStart))
        {
            var written = oldBeat.Select(move => (move.Source, Note: WrittenNote(score, items[move.Plan]))).ToList();
            bool allChanged = written.All(entry => entry.Note is { } note && ((int)note.String != entry.Source.StringNumber || note.Fret != entry.Source.Template.Fret));
            if (!allChanged)
            {
                continue;
            }

            // A held note has the line on every tied part.
            places.AddRange(written.SelectMany(entry => SkipRules.TieOf(entry.Note!)
                .Where(piece => entry.Source.BeatEffects!.IsBarreOf(piece.Beat))
                .Select(piece => (piece.Beat, piece, entry.Source.StringNumber!.Value, (int)entry.Source.Template.Fret))));
        }

        return places.GroupBy(place => place.Beat)
            .Where(beat => BarreLine.Follow(beat.Key, beat.Select(place => (place.Note, place.String, place.Fret)).ToList()))
            .Select(beat => (int)beat.Key.Voice.Bar.Index + 1)
            .ToList();
    }

    /// <summary>The finger rule of <see cref="BarreLine.TakeOffFingers"/> for the written notes, those of one old beat together; how many notes lost one.</summary>
    private int TakeOffFingers(Score score, SelectedItem?[] items)
    {
        int count = 0;
        foreach (var oldBeat in handMoves.GroupBy(move => move.Source.WrittenStart))
        {
            var places = oldBeat.Select(move => (Note: WrittenNote(score, items[move.Plan]), move.Source))
                .Where(entry => entry.Note is { IsStringed: true })
                .Select(entry => (entry.Note!, entry.Source.StringNumber!.Value, (int)entry.Source.Template.Fret))
                .ToList();
            var lost = BarreLine.TakeOffFingers(places);
            // A held note has its finger on every tied part.
            foreach (var piece in lost.SelectMany(SkipRules.TieOf))
            {
                piece.LeftHandFinger = Fingers.Unknown;
            }

            count += lost.Count;
        }

        return count;
    }

    private static Note? WrittenNote(Score score, SelectedItem? item) =>
        item?.NoteKey is { } key && Selection.Find(score, item.Position) is { } beat ? Selection.NoteByKey(beat, key) : null;

    /// <summary>
    /// A tied piece sounds on as its note started, so it takes the loudness of the first beat (else a stray mark is drawn under the tie). A beat
    /// where another note starts keeps its own.
    /// </summary>
    private static void GiveTiedPiecesTheDynamic(Note first)
    {
        var tiedBeats = SkipRules.TieOf(first).Skip(1).Select(piece => piece.Beat).Where(beat => beat.Notes.All(note => note.IsTieDestination));
        foreach (var beat in tiedBeats)
        {
            SetDynamics(beat, first.Beat.Dynamics);
        }
    }

    /// <summary>
    /// A note that stays may hold on over a place a note left: the tied piece written there takes the loudness of its own first beat, not the one
    /// of the note that is gone.
    /// </summary>
    private static void TakeLoudnessOverTies(List<Voice> voices, IReadOnlyList<int> changedBars, HashSet<long> keptPlaces)
    {
        // The command's own bars in their order, so the first piece of a tie is done before the later ones.
        foreach (var beat in voices.Where(voice => changedBars.Contains((int)voice.Bar.Index)).SelectMany(voice => voice.Beats))
        {
            bool isTiedOnly = beat.Notes.Count > 0 && beat.Notes.All(note => note.IsTieDestination);
            if (isTiedOnly && !keptPlaces.Contains(NoteCopies.StartOf(beat)) && beat.Notes[0].TieOrigin is { } origin)
            {
                SetDynamics(beat, origin.Beat.Dynamics);
            }
        }
    }

    private static void SetDynamics(Beat beat, DynamicValue dynamics)
    {
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }
    }
}
