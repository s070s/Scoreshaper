using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Audio;

/// <summary>The unsure notes still to check and the one the musician is looking at; what undo puts back.</summary>
public sealed record ReviewState(IReadOnlyList<NoteMark> UnsureNotes, int CurrentIndex);

/// <summary>The list before and after one step of the history that changed it.</summary>
internal sealed record MarkStep(ReviewState Before, ReviewState After);

/// <summary>
/// Checking the unsure notes of a song made from audio, in the editor: step to the next or previous one, keep it (it is sure now),
/// delete it or accept them all. Every such action is a command in the <see cref="EditHistory"/>, so it is undone with the marks it changed.
/// Every other edit of the history moves the marks along with their notes, or takes the mark off the note it corrects (a new string, fret,
/// pitch or length) or removes (<see cref="FollowedMarks"/>). <see cref="Check"/> is what a save writes into the file; at 0 left it says
/// checked and the song is normal input again.
/// </summary>
public sealed class AudioReview
{
    private readonly Score score;
    private readonly EditHistory history;
    private IReadOnlyList<NoteMark> unsure;
    private int currentIndex;

    // Where the cursor is while it is on no unsure note; null while the note at currentIndex is the current one.
    private (int Bar, int TickInBar)? cursorPlace;

    /// <param name="score">The song in the editor.</param>
    /// <param name="history">The editor's undo list; every action goes through it.</param>
    /// <param name="unsureNotes">The marks still unchecked, as the song file's check entry holds them.</param>
    public AudioReview(Score score, EditHistory history, IEnumerable<NoteMark> unsureNotes)
    {
        this.score = score;
        this.history = history;
        unsure = unsureNotes.ToList();
        history.Review = this;
    }

    /// <summary>The counter: how many notes are still unchecked.</summary>
    public int Left => unsure.Count;

    public IReadOnlyList<NoteMark> UnsureNotes => unsure;

    /// <summary>The note being checked, or null when none is left or the cursor is not on an unsure note.</summary>
    public NoteMark? Current => unsure.Count == 0 || cursorPlace is not null ? null : unsure[currentIndex];

    /// <summary>What a save writes: the notes left, and checked once none is left.</summary>
    public AudioCheck Check => new(unsure.Count == 0, unsure);

    /// <summary>True when the last saved file holds no note to check.</summary>
    public bool IsDone { get; private set; }

    /// <summary>The check bar shows while notes are left, and after that until a save wrote the finished list.</summary>
    public bool IsBarShown => Left > 0 || !IsDone;

    /// <summary>The song was saved (not as a copy): the file now holds the list as it is.</summary>
    public void Saved() => IsDone = Left == 0;

    /// <summary>Makes the unsure note under the cursor the current one, or none when the cursor is not on an unsure note. Call it on every cursor move.</summary>
    public void FollowCursor(EditorCursor cursor)
    {
        var note = cursor.MatchingNote;
        int found = note is null ? -1 : IndexOfMarkOn(note);
        if (found >= 0)
        {
            currentIndex = found;
            cursorPlace = null;
            return;
        }

        cursorPlace = (cursor.Bar, (int)(cursor.CurrentBeat?.PlaybackStart ?? 0));
    }

    /// <summary>Goes to the next unsure note from the current one or from the cursor's place (the first after the last); null when none is left.</summary>
    public NoteMark? Next() => MoveBy(1);

    /// <summary>Goes to the previous unsure note (the last before the first); null when none is left.</summary>
    public NoteMark? Previous() => MoveBy(-1);

    /// <summary>The beat the mark belongs to, for the note commands (a fret, pitch or length change).</summary>
    public BeatPosition? PositionOf(NoteMark mark)
    {
        var beat = FindBeat(score, mark);
        return beat is null ? null : BeatPosition.Of(beat);
    }

    /// <summary>The note is right as it is: it becomes sure.</summary>
    public EditResult Keep(NoteMark mark) => history.Do(new KeepUnsureNoteCommand(this, mark));

    /// <summary>The note is wrong: it is removed from the song.</summary>
    public EditResult Delete(NoteMark mark) => history.Do(new DeleteUnsureNoteCommand(this, mark));

    /// <summary>Makes every unsure note sure. Always available; the musician's own choice.</summary>
    public EditResult AcceptAll() => history.Do(new AcceptAllUnsureNotesCommand(this));

    internal ReviewState Capture() => new(unsure, currentIndex);

    internal void Restore(ReviewState state)
    {
        unsure = state.UnsureNotes;
        currentIndex = state.CurrentIndex;
        cursorPlace = null;
    }

    /// <summary>
    /// The notes of the marks before a command changes the song; null when there is nothing to follow: no note is left, or the command is one of
    /// the check list's own, which keeps the list itself.
    /// </summary>
    internal FollowedMarks? Follow(IEditCommand command) =>
        unsure.Count == 0 || command is ReviewCommand ? null : FollowedMarks.Capture(score, unsure);

    /// <summary>Takes the marks as they are after the command; null when the list is as it was.</summary>
    internal MarkStep? Settle(FollowedMarks followed, IEditCommand command)
    {
        var now = followed.After(command);
        if (now.SequenceEqual(unsure.Select(mark => (NoteMark?)mark)))
        {
            return null;
        }

        var before = Capture();
        var current = now[currentIndex];
        // The current note was corrected or removed: the next step goes on from its place.
        if (current is null)
        {
            cursorPlace ??= (unsure[currentIndex].Bar, unsure[currentIndex].TickInBar);
        }

        unsure = [.. now.OfType<NoteMark>().OrderBy(mark => mark.Bar).ThenBy(mark => mark.TickInBar)];
        currentIndex = current is null ? 0 : unsure.TakeWhile(mark => mark != current).Count();
        return new MarkStep(before, Capture());
    }

    internal bool IsUnsure(NoteMark mark) => unsure.Contains(mark);

    /// <summary>Takes the notes out of the list; the one after the current place becomes the current note.</summary>
    internal void Resolve(IReadOnlyCollection<NoteMark> marks)
    {
        unsure = unsure.Where(mark => !marks.Contains(mark)).ToList();
        currentIndex = unsure.Count == 0 ? 0 : Math.Min(currentIndex, unsure.Count - 1);
        cursorPlace = null;
    }

    // The beat that starts at the mark's place and holds the marked note, in any voice (piano notes of different lengths are in different voices);
    // when no beat holds it, the first beat at that place (its note was changed or removed).
    internal static Beat? FindBeat(Score score, NoteMark mark) => FindNote(score, mark)?.Beat ?? BeatsAt(score, mark).FirstOrDefault();

    // Every staff of the track: a piano track keeps its low notes in the second one.
    private static IEnumerable<Beat> BeatsAt(Score score, NoteMark mark)
    {
        var staves = score.Tracks.ElementAtOrDefault(mark.Track)?.Staves ?? [];
        var voices = staves.SelectMany(staff => staff.Bars.ElementAtOrDefault(mark.Bar)?.Voices ?? []);
        return voices.SelectMany(voice => voice.Beats).Where(beat => (int)beat.PlaybackStart == mark.TickInBar);
    }

    /// <summary>True for a note without a string on a track that is not a drum kit: a piano note, which the words name like any other note.</summary>
    public bool IsPianoNote(NoteMark mark) =>
        mark.String == 0 && score.Tracks.ElementAtOrDefault(mark.Track)?.Staves.ElementAtOrDefault(0) is { IsPercussion: false };

    /// <summary>The note of the mark in the song, or null when it is not there any more.</summary>
    public static Note? FindNote(Score score, NoteMark mark) => FindNote(score, mark, null);

    /// <summary>As <see cref="FindNote(Score, NoteMark)"/>, leaving out the notes that have a mark already.</summary>
    internal static Note? FindNote(Score score, NoteMark mark, IReadOnlySet<Note>? taken)
    {
        var marked = BeatsAt(score, mark).SelectMany(beat => beat.Notes).Where(note => IsMarkedNote(note, mark) && taken?.Contains(note) != true).ToList();
        // Two voices can hold a note on one string at one place, so the one of the mark's pitch comes first.
        return marked.FirstOrDefault(note => EditorCursor.SoundOf(note) == mark.Pitch) ?? marked.FirstOrDefault();
    }

    // A stringed note is found by its string. A note without a string is a drum hit (the beat has one note of the mark's drum sound) or a piano
    // note, and a piano chord has many of them in one beat, so it is found by its pitch too.
    internal static bool IsMarkedNote(Note note, NoteMark mark)
    {
        if (mark.String != 0)
        {
            return note.IsStringed && (int)note.String == mark.String;
        }

        return !note.IsStringed && (note.IsPercussion || (int)note.RealValue == mark.Pitch);
    }

    private NoteMark? MoveBy(int step)
    {
        if (unsure.Count == 0)
        {
            return null;
        }

        int start = cursorPlace is { } place ? IndexFrom(place, step) : currentIndex + step;
        // A mark whose note was taken out or moved has nothing the cursor can stand on, so it is stepped over.
        var inStepOrder = Enumerable.Range(0, unsure.Count).Select(steps => Wrapped(start + (steps * step)));
        int found = inStepOrder.FirstOrDefault(index => FindNote(score, unsure[index]) is not null, -1);
        if (found < 0)
        {
            return null;
        }

        currentIndex = found;
        cursorPlace = null;
        return unsure[currentIndex];
    }

    private int Wrapped(int index) => ((index % unsure.Count) + unsure.Count) % unsure.Count;

    /// <summary>
    /// The mark a step from the cursor's place starts at: forwards the first at or after it, backwards the last before it. The marks are in
    /// the order of the song. Past either end it is -1 or the count, which <see cref="Wrapped"/> takes round.
    /// </summary>
    private int IndexFrom((int Bar, int TickInBar) place, int step)
    {
        int marksBefore = unsure.Count(mark => Comparer<(int, int)>.Default.Compare((mark.Bar, mark.TickInBar), place) < 0);
        return step > 0 ? marksBefore : marksBefore - 1;
    }

    private int IndexOfMarkOn(Note note)
    {
        var bar = note.Beat.Voice.Bar;
        return Enumerable.Range(0, unsure.Count).FirstOrDefault(
            index => unsure[index].Track == bar.Staff.Track.Index && unsure[index].Bar == bar.Index && FindNote(score, unsure[index]) == note,
            -1);
    }
}

/// <summary>The base of the review commands: they keep the list as it was, and undo puts it back.</summary>
public abstract class ReviewCommand(AudioReview review) : IEditCommand
{
    private ReviewState? before;

    protected AudioReview Review => review;

    public abstract string Description { get; }

    public EditResult Apply(Score score)
    {
        before = review.Capture();
        var result = Change(score);
        if (!result.Success)
        {
            review.Restore(before);
        }

        return result;
    }

    public void Undo(Score score)
    {
        UndoChange(score);
        review.Restore(before!);
    }

    /// <summary>Makes the change to the song and the list; a refused change leaves both as they were.</summary>
    protected abstract EditResult Change(Score score);

    /// <summary>Takes back the change to the song (the list is put back by <see cref="Undo"/>).</summary>
    protected virtual void UndoChange(Score score)
    {
    }

    protected EditResult CheckUnsure(NoteMark mark) =>
        review.IsUnsure(mark) ? EditResult.Done([]) : EditResult.Refused("This note is not on the list of notes to check.");
}

/// <summary>The unsure note is right: it is sure now. The song itself does not change.</summary>
public sealed class KeepUnsureNoteCommand(AudioReview review, NoteMark mark) : ReviewCommand(review), IKeepsPlaying
{
    public override string Description => "Keep unsure note";

    protected override EditResult Change(Score score)
    {
        var check = CheckUnsure(mark);
        if (check.Success)
        {
            Review.Resolve([mark]);
        }

        return check;
    }
}

/// <summary>Every unsure note is sure. The song itself does not change.</summary>
public sealed class AcceptAllUnsureNotesCommand(AudioReview review) : ReviewCommand(review), IKeepsPlaying
{
    public override string Description => "Accept all unsure notes";

    protected override EditResult Change(Score score)
    {
        if (Review.Left == 0)
        {
            return EditResult.Refused("No notes are left to check.");
        }

        Review.Resolve(Review.UnsureNotes.ToList());
        return EditResult.Done([]);
    }
}

/// <summary>
/// Removes the unsure note from the song, with every note held from it (a beat left without notes is a rest of the same length), and from the list.
/// </summary>
public sealed class DeleteUnsureNoteCommand(AudioReview review, NoteMark mark) : ReviewCommand(review)
{
    private BeatSnapshot? snapshot;

    public override string Description => "Delete unsure note";

    protected override EditResult Change(Score score)
    {
        var check = CheckUnsure(mark);
        if (!check.Success)
        {
            return check;
        }

        var note = AudioReview.FindNote(score, mark);
        if (note is null)
        {
            return EditResult.Refused("This note is not in the song any more.");
        }

        var held = NoteAndAllHeldFromIt(note);
        var beats = held.Select(part => part.Beat).ToList();
        // A removed part can have a mark of its own, which goes with it.
        var marks = Review.UnsureNotes
            .Where(other => AudioReview.FindNote(score, other) is { } found && held.Contains(found))
            .Append(mark)
            .ToList();
        // The beats of an earlier note it is held from change too: their tie ends here.
        snapshot = BeatSnapshot.Take(beats.Concat(TieRelease.Partners(beats)).Distinct());
        TieRelease.ReleaseFromBefore(note);
        held.ForEach(Remove);

        var result = BarRules.FinishAndCheck(snapshot);
        if (result.Success)
        {
            NoteCommand.RefreshBars(snapshot.Bars);
            Review.Resolve(marks);
        }

        return result;
    }

    // The note and the notes tied on to it, also over bar lines: they are one sound.
    private static List<Note> NoteAndAllHeldFromIt(Note note)
    {
        var held = new List<Note>();
        for (var part = note; part is not null; part = part.TieDestination)
        {
            held.Add(part);
        }

        return held;
    }

    private static void Remove(Note note)
    {
        var beat = note.Beat;
        beat.RemoveNote(note);
        NoteCommand.NumberNotes(beat);
        if (beat.Notes.Count == 0)
        {
            BeatEffects.ClearNoteMarks(beat);
        }
    }

    protected override void UndoChange(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }
}
