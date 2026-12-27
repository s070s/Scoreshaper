using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The selected notes and beats as the objects of the song, held for one change only: the editor takes them before the change and puts the selection on
/// their new places and strings after it. A beat cut at a bar line keeps its first piece as the same object; the new tied pieces join the selection.
/// An item whose beat left the song (deleted, or its track or bar is gone) is dropped; one whose beat was replaced by a new one at its place keeps that
/// place. Nothing is read when nothing is selected.
/// </summary>
internal sealed class KeptSelection
{
    private readonly Score score;
    private readonly List<Held> entries = [];
    // Every beat of the staves with something selected, as before the change: a beat that is not in it was made by the change.
    private readonly HashSet<Beat> beatsBefore = [];
    private readonly HashSet<Staff> staves = [];
    private Held? anchor;

    /// <summary>One item with the beat it named, and the note for an item that names one.</summary>
    private sealed record Held(SelectedItem Item, Beat Beat, Note? Note);

    private KeptSelection(Score score) => this.score = score;

    public static KeptSelection Capture(Score score, Selection selection)
    {
        var kept = new KeptSelection(score);
        foreach (var item in selection.Items)
        {
            if (kept.Hold(item) is { } held)
            {
                kept.entries.Add(held);
            }
        }

        if (selection.Anchor is { } position)
        {
            kept.anchor = kept.Hold(new SelectedItem(position, null));
        }

        return kept;
    }

    public void Restore(Selection selection)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var items = new List<SelectedItem>();
        // The set tells at once whether an item is in the list already (a search of the list for each item takes seconds for a whole song).
        var seen = new HashSet<SelectedItem>();
        foreach (var held in entries)
        {
            if (Moved(held) is not { } moved)
            {
                continue;
            }

            if (seen.Add(moved))
            {
                items.Add(moved);
            }

            items.AddRange(LaterPieces(held).Where(seen.Add));
        }

        selection.Restore(items, anchor is null ? null : Moved(anchor)?.Position);
        selection.Refresh(score);
    }

    private Held? Hold(SelectedItem item)
    {
        if (Selection.Find(score, item.Position) is not { } beat)
        {
            return null;
        }

        var staff = beat.Voice.Bar.Staff;
        if (staves.Add(staff))
        {
            beatsBefore.UnionWith(staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats));
        }

        var note = item.NoteKey is { } key ? Selection.NoteByKey(beat, key) : null;
        return new Held(item, beat, note);
    }

    /// <summary>Where the item is now, or null when its music left the song. An item that did not move is given back as it was.</summary>
    private SelectedItem? Moved(Held held)
    {
        var (item, beat, note) = held;
        if (note is not null && IsNoteInSong(note))
        {
            return Unchanged(item, new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note)));
        }

        if (IsInSong(beat))
        {
            return Unchanged(item, new SelectedItem(BeatPosition.Of(beat), item.NoteKey));
        }

        return ReplacedAt(item, beat.Voice.Bar);
    }

    private static SelectedItem Unchanged(SelectedItem before, SelectedItem now) => before == now ? before : now;

    /// <summary>The item at its place in the bar when the change put a new beat there; null when the bar is gone or the place holds older music.</summary>
    private SelectedItem? ReplacedAt(SelectedItem item, Bar bar)
    {
        if (!IsBarInSong(bar))
        {
            return null;
        }

        var position = item.Position with { Track = (int)bar.Staff.Track.Index, Bar = (int)bar.Index };
        var now = Selection.Find(score, position);
        bool isNewBeat = now is not null && !beatsBefore.Contains(now);
        return isNewBeat ? Unchanged(item, item with { Position = position }) : null;
    }

    /// <summary>The tied pieces the change made after the item's note or beat, when it cut it at a bar line.</summary>
    private IEnumerable<SelectedItem> LaterPieces(Held held)
    {
        if (held.Note is { } note)
        {
            return IsNoteInSong(note) ? LaterNotes(note) : [];
        }

        return held.Item.IsWholeBeat && IsInSong(held.Beat) ? LaterBeats(held.Beat) : [];
    }

    private IEnumerable<SelectedItem> LaterNotes(Note note)
    {
        for (var piece = note.TieDestination; piece is not null && IsNewAndInSong(piece.Beat); piece = piece.TieDestination)
        {
            yield return new SelectedItem(BeatPosition.Of(piece.Beat), Selection.NoteKey(piece));
        }
    }

    private IEnumerable<SelectedItem> LaterBeats(Beat beat)
    {
        for (var piece = beat; piece.NextBeat is { } next && IsTiedPiece(piece, next); piece = next)
        {
            yield return new SelectedItem(BeatPosition.Of(next), null);
        }
    }

    private bool IsTiedPiece(Beat piece, Beat next) =>
        IsNewAndInSong(next) && next.Notes.Count > 0 && next.Notes.All(note => note.IsTieDestination && note.TieOrigin?.Beat == piece);

    private bool IsNewAndInSong(Beat beat) => !beatsBefore.Contains(beat) && IsInSong(beat);

    private bool IsNoteInSong(Note note) => Selection.Holds(score, note);

    private bool IsInSong(Beat beat) => Selection.Holds(score, beat);

    // A deleted track keeps its bars, so the track has to be checked too: its number may be the next track's now.
    private bool IsBarInSong(Bar bar) =>
        bar.Staff is { } staff
        && ReferenceEquals(score.Tracks.ElementAtOrDefault((int)staff.Track.Index), staff.Track)
        && ReferenceEquals(staff.Bars.ElementAtOrDefault((int)bar.Index), bar);
}

/// <summary>
/// The selection from before each step of the history, so an undo can give it back. It holds places only, no notes or beats. A step made with
/// nothing selected has no record.
/// </summary>
internal sealed class StepSelections
{
    private readonly ConditionalWeakTable<IEditCommand, Step> steps = new();

    /// <summary>
    /// <paramref name="Left"/> is the selection as the step left it: an undo sees from it whether something else was picked since.
    /// <paramref name="Written"/> are the notes a step of the piano roll wrote, which the roll selects after it; null for any other step.
    /// </summary>
    internal sealed record Step(IReadOnlyList<SelectedItem> Before, BeatPosition? Anchor, IReadOnlyList<SelectedItem> Left, IReadOnlyList<SelectedItem>? Written);

    public void Remember(
        IEditCommand command, IReadOnlyList<SelectedItem> before, BeatPosition? anchor, IReadOnlyList<SelectedItem> left,
        IReadOnlyList<SelectedItem>? written = null)
    {
        // A step of the roll counts also with nothing selected before it: its undo then selects nothing.
        if (before.Count == 0 && written is null)
        {
            steps.Remove(command);
            return;
        }

        // Most edits move nothing: one list then serves both, so a long history of a large selection stays small.
        steps.AddOrUpdate(command, new Step(before, anchor, left.SequenceEqual(before) ? before : left, written));
    }

    /// <summary>The record of a step of the piano roll; null for any other step.</summary>
    public Step? OfRollStep(IEditCommand? command) => command is not null && steps.TryGetValue(command, out var step) && step.Written is not null ? step : null;

    /// <summary>Steps made one: it keeps the selection from before the first and the notes the last one wrote, when the first is a step of the roll.</summary>
    public void Join(IEditCommand first, IEditCommand last, IEditCommand joined)
    {
        if (OfRollStep(first) is { } start)
        {
            var end = OfRollStep(last) ?? start;
            steps.AddOrUpdate(joined, start with { Left = end.Left, Written = end.Written });
        }
    }

    /// <summary>
    /// After the undo of <paramref name="command"/>: gives back the selection from before it. Notes picked since the step
    /// (<paramref name="selectedAtUndo"/> is not what it left) stay selected instead. True when the selection from before is back.
    /// </summary>
    public bool PutBack(IEditCommand command, IReadOnlyList<SelectedItem> selectedAtUndo, Selection selection, Score score)
    {
        if (!steps.TryGetValue(command, out var step))
        {
            return false;
        }

        bool isPickedSince = !selection.IsEmpty && !selectedAtUndo.SequenceEqual(step.Left);
        if (isPickedSince)
        {
            return false;
        }

        selection.Restore(step.Before, step.Anchor);
        selection.Refresh(score);
        // Edit one voice may have been switched on since the step: the other voices stay out.
        selection.LetGoOfOtherVoices(score);
        return true;
    }

    /// <summary>True when these notes are the selection as the step left it.</summary>
    public bool LeftAs(IEditCommand command, IReadOnlyList<SelectedItem> selected) =>
        steps.TryGetValue(command, out var step) && step.Left.SequenceEqual(selected);

    /// <summary>True when the step was made with exactly these notes selected.</summary>
    public bool StartedFrom(IEditCommand command, IReadOnlyList<SelectedItem> selected) =>
        steps.TryGetValue(command, out var step) && step.Before.SequenceEqual(selected);
}

/// <summary>
/// Selected items by their written time, pitch and string. A step of the roll can change how many beats a bar has, so after its undo or redo the number
/// of a beat names other music.
/// </summary>
internal static class TimedSelection
{
    private const double SameStart = 1;

    internal sealed record Timed(SelectedItem Item, double Start, int? Pitch, double? String);

    public static List<Timed> Capture(Score score, IReadOnlyList<SelectedItem> items)
    {
        var timed = new List<Timed>();
        foreach (var item in items)
        {
            if (Selection.Find(score, item.Position) is not { } beat)
            {
                continue;
            }

            var note = item.NoteKey is { } key ? Selection.NoteByKey(beat, key) : null;
            timed.Add(new Timed(item, TupletTime.StartInBar(beat), note is null ? null : EditorCursor.SoundOf(note), note?.String));
        }

        return timed;
    }

    /// <summary>The same notes and beats in the song as it is now; what is gone is left out.</summary>
    public static List<SelectedItem> Find(Score score, List<Timed> timed) => timed.Select(entry => Now(score, entry)).OfType<SelectedItem>().Distinct().ToList();

    private static SelectedItem? Now(Score score, Timed entry)
    {
        if (Selection.Find(score, entry.Item.Position with { Beat = 0 }) is not { } first)
        {
            return null;
        }

        var beats = first.Voice.Beats.Where(beat => Math.Abs(TupletTime.StartInBar(beat) - entry.Start) < SameStart);
        if (entry.Item.IsWholeBeat)
        {
            return beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).LastOrDefault();
        }

        var note = beats.SelectMany(beat => beat.Notes).FirstOrDefault(note => EditorCursor.SoundOf(note) == entry.Pitch && note.String == entry.String);
        return note is null ? null : new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note));
    }
}
