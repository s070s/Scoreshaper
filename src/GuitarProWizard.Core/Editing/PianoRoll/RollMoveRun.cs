namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Holding an arrow key is one movement: while the same notes are moved press after press, each press is worked out from the notes as they were
/// before the first one, so a note they pass on the way keeps its length. The run goes on while the last step of the history is its own, the
/// selection is what that step placed, and track, voice and grid hold. Each press stays one undo step.
/// </summary>
public sealed class RollMoveRun(EditHistory history)
{
    /// <summary>The notes of the first press, how far they are now, and the history step of the last press.</summary>
    private sealed record Run(RollKeyContext Context, List<RollNote> FirstNotes)
    {
        public long Ticks { get; init; }

        public int Semitones { get; init; }

        public IRollEditCommand? Step { get; init; }

        /// <summary>The move inside <see cref="Step"/>; null when the notes are back where they were.</summary>
        public RollRunStep? Move { get; init; }

        public int TakeBacks { get; init; }
    }

    private Run? applied;

    // What the last press asked for: it counts once the history holds its step (a refused one never does).
    private Run? offered;

    /// <summary>True for the history this run was made for (another song has another one).</summary>
    public bool IsOf(EditHistory other) => ReferenceEquals(history, other);

    internal RollKeyEdit Press(RollModel model, List<RollNote> notes, RollKeyContext context, long ticks, int semitones)
    {
        if (offered is not null && ReferenceEquals(history.LastCommand, offered.Step))
        {
            applied = offered;
        }

        offered = null;
        var run = applied is not null && GoesOn(applied, notes, context) ? applied : new Run(context, notes);
        var (totalTicks, totalSemitones) = RollKeyEdits.Clamp(model, run.FirstNotes, context, run.Ticks + ticks, run.Semitones + semitones);
        if (totalTicks == run.Ticks && totalSemitones == run.Semitones)
        {
            return RollKeyEdit.Refused(RollKeyEdits.WhyNotMoved(run.FirstNotes, ticks, semitones, context.IsDrumStaff));
        }

        bool isBack = totalTicks == 0 && totalSemitones == 0;
        var whole = isBack ? null : RollKeyEdits.Move(model, run.FirstNotes, context, totalTicks, totalSemitones);
        if (whole is { Command: null })
        {
            return whole;
        }

        var move = whole?.Command is { } change ? new RollRunStep(change) : null;
        IRollEditCommand step = run.Move is null ? move! : new ReplaceLastStepCommand(run.Move, move, [.. run.FirstNotes.Select(note => note.Item)]);
        offered = run with { Ticks = totalTicks, Semitones = totalSemitones, Step = step, Move = move, TakeBacks = history.TakeBacks };

        var area = whole?.Area ?? RollKeyEdits.AreaOf(run.FirstNotes, context.DrumRows);
        return new RollKeyEdit(whole?.Command, "", area, whole?.PitchToHear ?? run.FirstNotes[0].Pitch) { Step = step };
    }

    private bool GoesOn(Run run, List<RollNote> notes, RollKeyContext context) =>
        ReferenceEquals(history.LastCommand, run.Step)
        && history.TakeBacks == run.TakeBacks
        // The drum rows are read again for each press, so they are left out of the comparison.
        && run.Context with { DrumRows = null } == context with { DrumRows = null }
        && run.Step!.Placed.ToHashSet().SetEquals(notes.Select(note => note.Item));
}
