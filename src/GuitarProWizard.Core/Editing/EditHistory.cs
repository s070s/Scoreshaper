using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The undo and redo list of one song. Do applies a command and records it; Undo and Redo walk the list without a
/// limit (a command keeps only what it changed). Redo runs Apply again on the same command object, so every command
/// must be safe to Apply again after its Undo.
/// </summary>
public sealed class EditHistory(Score score)
{
    private readonly List<IEditCommand> undoList = [];
    private readonly List<IEditCommand> redoList = [];
    private readonly ConditionalWeakTable<IEditCommand, CursorPlace> places = new();
    // The list of unsure notes before and after each step that changed it.
    private readonly ConditionalWeakTable<IEditCommand, MarkStep> markSteps = new();
    // The list from before the first press of a run, for the step that replaced the press before (the next press takes it back to there).
    private readonly ConditionalWeakTable<IEditCommand, ReviewState> marksBeforeRuns = new();
    private int savedSteps;

    /// <summary>The selection from before each step, kept beside its cursor place (<see cref="EditorScreen"/> fills and reads it).</summary>
    internal StepSelections StepSelections { get; } = new();
    // The notes outside their track's range as the song is now (null when not known: after an undo or redo); an edit needs it twice and the song has 64,000 notes.
    private HashSet<(Track Track, int Bar, int Voice, int Beat, int Pitch)>? outsideKeys;
    private IEditCommand? savedLastCommand;

    /// <summary>Held by a pool thread that reads the song; every change of the song waits for it.</summary>
    public SongReadGate ReadGate { get; } = new();

    /// <summary>Counts the changes of the song itself (every do, undo, redo and withdraw), so what was worked out from the song can tell it is out of date.</summary>
    public int SongRevision { get; private set; }

    // Counts the changes made to any song. Every change of the open song is made on the window's thread, so one count for each thread is enough.
    [ThreadStatic]
    private static long changeStamp;

    /// <summary>A number that is another one after each change of a song on this thread (<see cref="EditorCloseGuard"/>).</summary>
    internal static long ChangeStamp => changeStamp;

    private void MarkSongChanged()
    {
        SongRevision++;
        changeStamp++;
        // What was worked out from the song's hits no longer counts.
        MainDrums.ForgetAll();
    }

    /// <summary>Raised after every change of the lists, for the toolbar buttons and the status line.</summary>
    public event Action? Changed;

    /// <summary>True while <see cref="Changed"/> is raised for a command that only changes how the song sounds (<see cref="IKeepsPlaying"/>): playing goes on.</summary>
    public bool ChangeKeepsPlaying { get; private set; }

    /// <summary>True while <see cref="Changed"/> is raised for the saved mark or the undo and redo lists only: the song itself is as it was.</summary>
    public bool ChangeIsOfTheList { get; private set; }

    /// <summary>Says where the cursor is when a command is applied; the history keeps it, so an undo or redo can bring the cursor back (E33).</summary>
    public Func<CursorPlace>? PlaceSource { get; set; }

    /// <summary>Where the last undone or redone change happened (null when the history did not know).</summary>
    public CursorPlace? LastMovedPlace { get; private set; }

    public int UndoSteps => undoList.Count;

    public int RedoSteps => redoList.Count;

    /// <summary>Counts every undo, redo and withdraw, so a run of arrow presses (<see cref="RollMoveRun"/>) knows that one came in between.</summary>
    internal int TakeBacks { get; private set; }

    /// <summary>The command the next undo takes back (null when there is none).</summary>
    public IEditCommand? LastCommand => undoList.Count == 0 ? null : undoList[^1];

    /// <summary>The command the next redo makes again (null when there is none).</summary>
    public IEditCommand? NextRedoCommand => redoList.Count == 0 ? null : redoList[^1];

    /// <summary>Where the cursor was when the next redo's change was first made (null when there is none or the history did not know).</summary>
    public CursorPlace? NextRedoPlace => redoList.Count == 0 ? null : PlaceOf(redoList[^1]);

    /// <summary>
    /// True when the song is not as it was when it was opened or last saved. Undo back to that point is clean again; a new change after
    /// an undo past it is not, even when the number of steps is the same (the last step is a different one).
    /// </summary>
    public bool IsModified => undoList.Count != savedSteps || (savedSteps > 0 && !ReferenceEquals(undoList[^1], savedLastCommand));

    /// <summary>The song as it is now is the saved one.</summary>
    public void MarkSaved()
    {
        savedSteps = undoList.Count;
        savedLastCommand = undoList.Count == 0 ? null : undoList[^1];
        Saved?.Invoke();
        RaiseListChanged();
    }

    /// <summary>Raised when the song as it is now became the saved one.</summary>
    public event Action? Saved;

    /// <summary>True for a song opened from a backup copy and not saved since.</summary>
    public bool IsRestoredCopy => savedSteps < 0;

    /// <summary>The song was opened from a backup copy: it differs from its file, whatever is undone, until it is saved.</summary>
    public void MarkUnsaved()
    {
        savedSteps = -1;
        savedLastCommand = null;
        changeStamp++;
        RaiseListChanged();
    }

    /// <summary>"Undo Set fret 5" for the next undo, or "" when there is nothing to undo.</summary>
    public string UndoText => undoList.Count == 0 ? "" : $"Undo {undoList[^1].Description}";

    /// <summary>"Redo Set fret 5" for the next redo, or "" when there is nothing to redo.</summary>
    public string RedoText => redoList.Count == 0 ? "" : $"Redo {redoList[^1].Description}";

    /// <summary>
    /// The check list of a song made from audio (it sets this itself; null for any other song). Its marks follow every change made here, and
    /// Undo, Redo and Withdraw give back the list of that step.
    /// </summary>
    internal AudioReview? Review { get; set; }

    /// <summary>Applies the command. A change that worked is recorded and ends the redo list; a refused one is not recorded.</summary>
    public EditResult Do(IEditCommand command)
    {
        var place = PlaceSource?.Invoke();
        var outsideBefore = outsideKeys ?? TrackRanges.OutsideKeys(score);
        int tracksBefore = score.Tracks.Count;
        int barsBefore = score.MasterBars.Count;
        // A press of a run is two edits: the press before is taken back, then the new move is made and compared with the song as it was then.
        var replacing = command as ReplaceLastStepCommand;
        var listBefore = Review?.Capture();
        var listBeforeRun = replacing is null ? null : TakeBackLast(replacing);
        var asked = replacing is null ? command : replacing.Now;
        var followed = asked is null ? null : Review?.Follow(asked);
        var result = ChangeSong(() => WithRecordingMarks(replacing is null ? command.Apply(score) : replacing.ApplyNow(score)));
        MarkSongChanged();
        if (!result.Success)
        {
            outsideKeys = outsideBefore;
            if (replacing is not null && listBefore is not null)
            {
                // The press before is made again, so its list is right again.
                Review!.Restore(listBefore);
            }

            return result;
        }

        // No slur may be left that leads to a rest or past the end of the song, whatever the command did.
        var (recorded, repaired) = ReadGate.Edit(() => SlurStepCommand.After(score, command, result));
        result = repaired;

        // Every edit that leaves notes outside the pitch range of their track still works, and says so (the notes are drawn red).
        // An edit that names its changed bars and leaves the tracks and bars as they were can only have moved notes in those bars.
        bool isLocal = result.ChangedBars.Count > 0 && score.Tracks.Count == tracksBefore && score.MasterBars.Count == barsBefore;
        var outsideNow = (isLocal ? TrackRanges.OutsideNotes(score, result.ChangedBars) : TrackRanges.OutsideNotes(score)).ToList();
        outsideKeys = isLocal ? TrackRanges.KeysAfter(outsideBefore, result.ChangedBars, outsideNow) : [.. outsideNow.Select(TrackRanges.KeyOf)];
        string warning = TrackRanges.Warning(outsideNow, outsideBefore, outsideKeys);
        result = warning.Length == 0 ? result : result with { Message = $"{result.Message} {warning}".Trim() };

        Remember(recorded, place, result);
        var marks = followed is null ? null : Review!.Settle(followed, asked!);
        RememberMarks(recorded, replacing is null || listBefore is null ? marks : ChangeSince(listBefore));
        if (listBeforeRun is not null)
        {
            marksBeforeRuns.AddOrUpdate(recorded, listBeforeRun);
        }

        undoList.Add(recorded);
        redoList.Clear();
        RaiseChanged(recorded);
        return result;
    }

    /// <summary>Takes the press before back, also its list of unsure notes; returns the list from before the first press (null without a review).</summary>
    private ReviewState? TakeBackLast(ReplaceLastStepCommand replacing)
    {
        var last = undoList.Count == 0 ? null : undoList[^1];
        ReviewState? first = null;
        if (last is not null)
        {
            // A first press has no kept list: the one its own Undo gives back is it.
            first = marksBeforeRuns.TryGetValue(last, out var kept) ? kept : MarksOf(last)?.Before;
        }

        first ??= Review?.Capture();
        ReadGate.Edit(() => replacing.TakeBack(score));
        if (first is not null)
        {
            Review!.Restore(first);
        }

        return first;
    }

    private MarkStep? ChangeSince(ReviewState before)
    {
        var now = Review!.Capture();
        return now.UnsureNotes.SequenceEqual(before.UnsureNotes) ? null : new MarkStep(before, now);
    }

    private void RaiseChanged(IEditCommand command)
    {
        ChangeKeepsPlaying = (command is SlurStepCommand step ? step.Inner : command) is IKeepsPlaying;
        try
        {
            Changed?.Invoke();
        }
        finally
        {
            ChangeKeepsPlaying = false;
        }
    }

    private void RaiseListChanged()
    {
        ChangeIsOfTheList = true;
        try
        {
            Changed?.Invoke();
        }
        finally
        {
            ChangeIsOfTheList = false;
        }
    }

    /// <summary>Makes the last <paramref name="count"/> steps one step (one Undo takes them all back); does nothing for fewer than two.</summary>
    public void JoinLast(int count)
    {
        if (count < 2 || count > undoList.Count)
        {
            return;
        }

        var steps = undoList.TakeLast(count).ToList();
        undoList.RemoveRange(undoList.Count - count, count);
        var joined = EntryCommand.OfDone(steps);
        if (places.TryGetValue(steps[0], out var firstPlace))
        {
            places.AddOrUpdate(joined, firstPlace);
        }

        StepSelections.Join(steps[0], steps[^1], joined);
        var changes = steps.Select(MarksOf).OfType<MarkStep>().ToList();
        if (changes.Count > 0)
        {
            RememberMarks(joined, new MarkStep(changes[0].Before, changes[^1].After));
        }

        undoList.Add(joined);
        RaiseListChanged();
    }

    /// <summary>
    /// Takes back the last <paramref name="steps"/> changes and forgets them: they go to neither list (a change shown for a moment, such as
    /// a tool's preview). Refused when there are fewer steps.
    /// </summary>
    public EditResult Withdraw(int steps)
    {
        if (steps < 1 || steps > undoList.Count)
        {
            return EditResult.Refused("There is nothing to take back.");
        }

        for (int step = 0; step < steps; step++)
        {
            var command = undoList[^1];
            UndoChange(command);
            MarkSongChanged();
            outsideKeys = null;
            LastMovedPlace = PlaceOf(command);
            undoList.RemoveAt(undoList.Count - 1);
        }

        Changed?.Invoke();
        return EditResult.Done([]);
    }

    /// <summary>The redo list as it is now, to give back with <see cref="RestoreRedo"/> after changes that were only shown.</summary>
    public IReadOnlyList<IEditCommand> HoldRedo() => [.. redoList];

    /// <summary>Puts back a redo list kept with <see cref="HoldRedo"/> (the song is as it was then).</summary>
    public void RestoreRedo(IReadOnlyList<IEditCommand> held)
    {
        redoList.Clear();
        redoList.AddRange(held);
        RaiseListChanged();
    }

    /// <summary>Takes back the last change; refused when there is none.</summary>
    public EditResult Undo()
    {
        if (undoList.Count == 0)
        {
            return EditResult.Refused("There is nothing to undo.");
        }

        var command = undoList[^1];
        UndoChange(command);
        MarkSongChanged();
        outsideKeys = null;
        LastMovedPlace = PlaceOf(command);
        undoList.RemoveAt(undoList.Count - 1);
        redoList.Add(command);
        RaiseChanged(command);
        return EditResult.Done([]);
    }

    /// <summary>Makes the last undone change again; refused when there is none.</summary>
    public EditResult Redo()
    {
        if (redoList.Count == 0)
        {
            return EditResult.Refused("There is nothing to redo.");
        }

        var command = redoList[^1];
        var result = ChangeSong(() => WithRecordingMarks(command.Apply(score)));
        TakeBacks++;
        MarkSongChanged();
        outsideKeys = null;
        if (!result.Success)
        {
            // The song is not as it was when the command was undone, so the rest of the redo list no longer fits it.
            redoList.Clear();
            Changed?.Invoke();
            return result;
        }

        LastMovedPlace = PlaceOf(command);
        redoList.RemoveAt(redoList.Count - 1);
        undoList.Add(command);
        if (MarksOf(command) is { } marks)
        {
            Review!.Restore(marks.After);
        }

        RaiseChanged(command);
        return result;
    }

    private void UndoChange(IEditCommand command)
    {
        TakeBacks++;
        ChangeSong(() =>
        {
            command.Undo(score);
            RollSustainPedals.DropHoldsOfNothing(score);
            SyncPointRule.Apply(score);
            return true;
        });
        if (MarksOf(command) is { } marks)
        {
            Review!.Restore(marks.Before);
        }
    }

    /// <summary>
    /// Changes the song. A change that fails half-way leaves the song marked as not saved, without telling the window: its listeners would draw a
    /// half-changed song, and a new backup copy of it would take the place of the last good one.
    /// </summary>
    private T ChangeSong<T>(Func<T> change)
    {
        try
        {
            return ReadGate.Edit(change);
        }
        catch
        {
            savedSteps = -1;
            savedLastCommand = null;
            changeStamp++;
            throw;
        }
    }

    /// <summary>The marks of the song's recording follow the rounds that are played after the change; the result goes on as it was.</summary>
    private EditResult WithRecordingMarks(EditResult result)
    {
        SyncPointRule.Apply(score);
        return result;
    }

    private MarkStep? MarksOf(IEditCommand command) => markSteps.TryGetValue(command, out var marks) ? marks : null;

    private void RememberMarks(IEditCommand command, MarkStep? marks)
    {
        if (marks is null)
        {
            markSteps.Remove(command);
            return;
        }

        markSteps.AddOrUpdate(command, marks);
    }

    private CursorPlace? PlaceOf(IEditCommand command) => places.TryGetValue(command, out var place) ? place : null;

    /// <summary>Keeps where the change happened: the cursor's place, or the first bar the change touched when that is somewhere else.</summary>
    private void Remember(IEditCommand command, CursorPlace? place, EditResult result)
    {
        if (place is null)
        {
            return;
        }

        bool isElsewhere = !place.IsAtEnd && result.ChangedBars.Count > 0 && !result.ChangedBars.Contains(place.Bar);
        places.AddOrUpdate(command, isElsewhere ? place with { Bar = result.ChangedBars.Min(), Beat = 0 } : place);
    }
}
