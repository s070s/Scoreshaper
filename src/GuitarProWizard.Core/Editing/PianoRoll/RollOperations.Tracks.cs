using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Move notes to another track (FR-S08) as one undo step: the notes leave the edited voice (<see cref="RollChangeCommand"/> with only removals) and are
/// written into the first voice of the other track (the roll's paste, <see cref="RollOperations.PasteAt"/>, so every note keeps its techniques and exact
/// values). If the second half is refused, the first is taken back and the song is as it was. <see cref="Placed"/> names the notes in their new track.
/// </summary>
public sealed class MoveNotesToTrackCommand(RollChangeCommand removal, RollChangeCommand addition) : IEditCommand
{
    public string Description => "Move notes to another track";

    /// <summary>Valid after Apply: the selection items of the notes in the other track.</summary>
    public IReadOnlyList<SelectedItem> Placed => addition.Placed;

    public EditResult Apply(Score score)
    {
        var taken = removal.Apply(score);
        if (!taken.Success)
        {
            return taken;
        }

        var written = addition.Apply(score);
        if (!written.Success)
        {
            removal.Undo(score);
            return written;
        }

        return EditResult.Done([.. taken.ChangedBars.Union(written.ChangedBars).Order()]);
    }

    public void Undo(Score score)
    {
        addition.Undo(score);
        removal.Undo(score);
    }
}

public static partial class RollOperations
{
    /// <summary>What <see cref="MoveToTrack"/> made: the command, or the sentence that says why not.</summary>
    public sealed record MoveResult(MoveNotesToTrackCommand? Command, string Refusal);

    /// <summary>
    /// Move to another track (FR-S08): the selected notes go to the first voice of the track <paramref name="targetTrack"/> (0-based), at the same time and
    /// the same sounding pitch; on a stringed track a note keeps its string when its pitch plays there, else the nearest fret is chosen. Refused for a drum
    /// track (either side), the same track, a track that is not in the song, and when the notes do not fit the other track (a tuplet in its bars, no string for
    /// a pitch). Tuplet and grace notes of the selection stay where they are and are named.
    /// </summary>
    public static MoveResult MoveToTrack(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int targetTrack, int stepTicks = 0, bool tripletGrid = false)
    {
        string problem = MoveProblem(score, model, targetTrack);
        if (problem.Length > 0)
        {
            return new MoveResult(null, problem);
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return new MoveResult(null, chosen.Refusal);
        }

        var clipboard = Copy(score, model, [.. chosen.Notes.Select(note => note.Item)]);
        var target = RollModel.Build(score, targetTrack, 0, 0);
        var pasted = PasteAt(target, clipboard, chosen.Notes.Min(note => note.Start), stepTicks: stepTicks, tripletGrid: tripletGrid);
        if (pasted.Command is null)
        {
            return new MoveResult(null, pasted.Refusal);
        }

        var removal = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, [.. chosen.Notes.Select(note => note.Item)], [], "Move notes to another track");
        return new MoveResult(new MoveNotesToTrackCommand(removal, pasted.Command), "");
    }

    /// <summary>"" when the notes may go to the track; else the reason.</summary>
    private static string MoveProblem(Score score, RollModel model, int targetTrack)
    {
        if (targetTrack < 0 || targetTrack >= score.Tracks.Count)
        {
            return $"The song has no track {targetTrack + 1}.";
        }

        if (targetTrack == model.TrackIndex)
        {
            return "The notes are in that track already. Choose another track.";
        }

        bool isDrumSide = RollDrumRows.IsDrumView(score.Tracks[model.TrackIndex].Staves[model.StaffIndex]) || RollDrumRows.IsDrumView(score.Tracks[targetTrack].Staves[0]);
        return isDrumSide ? "Drum notes are drum sounds, not pitches: they cannot move to or from another track." : "";
    }
}
