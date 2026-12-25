using System.Runtime.CompilerServices;
using AlphaTab.Model;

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
    private int savedSteps;
    // The notes outside their track's range as the song is now (null when not known: after an undo or redo); an edit needs it twice and the song has 64,000 notes.
    private HashSet<(int Track, int Bar, int Voice, int Beat, int Pitch)>? outsideKeys;
    private IEditCommand? savedLastCommand;

    /// <summary>Held by a pool thread that reads the song; every change of the song waits for it.</summary>
    public SongReadGate ReadGate { get; } = new();

    /// <summary>Counts the changes of the song itself (every do, undo, redo and withdraw), so what was worked out from the song can tell it is out of date.</summary>
    public int SongRevision { get; private set; }

    /// <summary>Raised after every change of the lists, for the toolbar buttons and the status line.</summary>
    public event Action? Changed;

    /// <summary>True while <see cref="Changed"/> is raised for a command that only changes how the song sounds (<see cref="IKeepsPlaying"/>): playing goes on.</summary>
    public bool ChangeKeepsPlaying { get; private set; }

    /// <summary>Says where the cursor is when a command is applied; the history keeps it, so an undo or redo can bring the cursor back (E33).</summary>
    public Func<CursorPlace>? PlaceSource { get; set; }

    /// <summary>Where the last undone or redone change happened (null when the history did not know).</summary>
    public CursorPlace? LastMovedPlace { get; private set; }

    public int UndoSteps => undoList.Count;

    public int RedoSteps => redoList.Count;

    /// <summary>The command the next undo takes back (null when there is none).</summary>
    public IEditCommand? LastCommand => undoList.Count == 0 ? null : undoList[^1];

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
        Changed?.Invoke();
    }

    /// <summary>The song was opened from a backup copy: it differs from its file, whatever is undone, until it is saved.</summary>
    public void MarkUnsaved()
    {
        savedSteps = -1;
        savedLastCommand = null;
        Changed?.Invoke();
    }

    /// <summary>"Undo Set fret 5" for the next undo, or "" when there is nothing to undo.</summary>
    public string UndoText => undoList.Count == 0 ? "" : $"Undo {undoList[^1].Description}";

    /// <summary>"Redo Set fret 5" for the next redo, or "" when there is nothing to redo.</summary>
    public string RedoText => redoList.Count == 0 ? "" : $"Redo {redoList[^1].Description}";

    /// <summary>Applies the command. A change that worked is recorded and ends the redo list; a refused one is not recorded.</summary>
    public EditResult Do(IEditCommand command)
    {
        var place = PlaceSource?.Invoke();
        var outsideBefore = outsideKeys ?? TrackRanges.OutsideKeys(score);
        int tracksBefore = score.Tracks.Count;
        int barsBefore = score.MasterBars.Count;
        var result = ReadGate.Edit(() => command.Apply(score));
        SongRevision++;
        if (!result.Success)
        {
            outsideKeys = outsideBefore;
            return result;
        }

        // Every edit that leaves notes outside the pitch range of their track still works, and says so (the notes are drawn red).
        // An edit that names its changed bars and leaves the tracks and bars as they were can only have moved notes in those bars.
        bool isLocal = result.ChangedBars.Count > 0 && score.Tracks.Count == tracksBefore && score.MasterBars.Count == barsBefore;
        var outsideNow = (isLocal ? TrackRanges.OutsideNotes(score, result.ChangedBars) : TrackRanges.OutsideNotes(score)).ToList();
        outsideKeys = isLocal ? TrackRanges.KeysAfter(outsideBefore, result.ChangedBars, outsideNow) : [.. outsideNow.Select(TrackRanges.KeyOf)];
        string warning = TrackRanges.Warning(outsideNow, outsideBefore);
        result = warning.Length == 0 ? result : result with { Message = $"{result.Message} {warning}".Trim() };

        Remember(command, place, result);
        undoList.Add(command);
        redoList.Clear();
        RaiseChanged(command);
        return result;
    }

    private void RaiseChanged(IEditCommand command)
    {
        ChangeKeepsPlaying = command is IKeepsPlaying;
        try
        {
            Changed?.Invoke();
        }
        finally
        {
            ChangeKeepsPlaying = false;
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
        var joined = new EntryCommand(steps);
        if (places.TryGetValue(steps[0], out var firstPlace))
        {
            places.AddOrUpdate(joined, firstPlace);
        }

        undoList.Add(joined);
        Changed?.Invoke();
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
            ReadGate.Edit(() => command.Undo(score));
            SongRevision++;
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
        Changed?.Invoke();
    }

    /// <summary>Takes back the last change; refused when there is none.</summary>
    public EditResult Undo()
    {
        if (undoList.Count == 0)
        {
            return EditResult.Refused("There is nothing to undo.");
        }

        var command = undoList[^1];
        ReadGate.Edit(() => command.Undo(score));
        SongRevision++;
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
        var result = ReadGate.Edit(() => command.Apply(score));
        SongRevision++;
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
        RaiseChanged(command);
        return result;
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
