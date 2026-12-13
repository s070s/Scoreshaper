using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's tools for several tracks and for keyboards (FR-S08 Move notes to another track, FR-S09 Copy notes to a new track, FR-S02 the sustain pedal)
/// as score tools (<see cref="EditorTools"/>). Like <see cref="RollNoteTools"/> each works on the active track as the roll edits it and is one undo step.
/// Move and Copy leave the new notes in their track selected; the roll shows them faintly until that track is active.
/// </summary>
public static class RollTrackTools
{
    private const string TrackKey = "track";
    private const int FirstTrackNumber = 1;
    private const int MostTrackNumber = 999;
    private const string NoPedalRange = "Select notes, or choose a stretch of time on the ruler, for the pedal.";

    /// <summary>The setting of Move to another track: the number of the track, counted from 1 as the track list counts.</summary>
    public static IReadOnlyList<ToolField> MoveFields { get; } = [ToolField.Number(TrackKey, "Move to track (number)", FirstTrackNumber, FirstTrackNumber, MostTrackNumber)];

    /// <summary>Move to another track: the selected notes leave the active track and go to the typed track, one undo step; the notes in their new track are the selection.</summary>
    public static EditResult MoveToTrack(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var made = RollOperations.MoveToTrack(
            screen.Score, model, RollNoteTools.SelectedItems(screen, model), values.Int(TrackKey) - FirstTrackNumber, screen.RollGridChoice.Ticks, screen.RollGridChoice.IsTriplet);
        if (made.Command is not { } command)
        {
            return EditResult.Refused(made.Refusal);
        }

        var result = screen.Apply(command);
        if (!result.Success)
        {
            return result;
        }

        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, command.Placed, SelectionCombine.Add);
        return result;
    }

    /// <summary>The sentence under the Move settings: how many notes go to which track.</summary>
    public static string PreviewMove(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        int count = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model)).Count;
        int target = values.Int(TrackKey) - FirstTrackNumber;
        if (count == 0)
        {
            return RollOperationSupport.NoneSelected;
        }

        return target >= 0 && target < screen.Score.Tracks.Count
            ? $"{RollOperationSupport.Plural(count, "note")} move to track {target + FirstTrackNumber} ({screen.Score.Tracks[target].Name})."
            : $"The song has no track {target + FirstTrackNumber}.";
    }

    /// <summary>
    /// Copy notes to a new track: the Editor's own New Track (<see cref="NewTrackCommand"/>) on the notes selected in the roll, one undo step. The copied notes
    /// in the new track are the selection afterwards.
    /// </summary>
    public static EditResult CopyToNewTrack(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return EditResult.Refused(RollOperationSupport.NoneSelected);
        }

        var copied = notes.Select(note => note.Item).ToList();
        var result = screen.Apply(new NewTrackCommand(copied));
        if (!result.Success)
        {
            return result;
        }

        int newTrack = screen.Score.Tracks.Count - 1;
        var inNewTrack = copied.Select(item => item with { Position = item.Position with { Track = newTrack } });
        screen.Selection.Clear();
        screen.Selection.Combine(screen.Score, [.. inNewTrack], SelectionCombine.Add);
        return result;
    }

    /// <summary>Sustain pedal: the pedal goes down for the time selection (else from the first selected note to the end of the last one), joined with any pedal that touches it.</summary>
    public static EditResult SetSustainPedal(EditorScreen screen, ToolValues values) => RunPedal(screen, isOn: true);

    /// <summary>Remove sustain pedal: every pedal stretch that overlaps the time selection (else the selected notes) is taken away.</summary>
    public static EditResult RemoveSustainPedal(EditorScreen screen, ToolValues values) => RunPedal(screen, isOn: false);

    private static EditResult RunPedal(EditorScreen screen, bool isOn)
    {
        var range = PedalRange(screen);
        if (range is null)
        {
            return EditResult.Refused(NoPedalRange);
        }

        return screen.Apply(new SustainPedalCommand(screen.ActiveTrack, staffIndex: 0, range.Start, range.End, isOn));
    }

    /// <summary>The stretch the pedal tools work on: the roll's time selection, else the selected notes from the first start to the last end; null when neither is there.</summary>
    private static RollTimeRange? PedalRange(EditorScreen screen)
    {
        if (screen.RollView?.TimeSelection is { IsEmpty: false } selection)
        {
            return selection.Normalized();
        }

        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        if (notes.Count == 0)
        {
            return null;
        }

        return new RollTimeRange(notes.Min(note => note.Start), notes.Max(note => note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks)));
    }
}
