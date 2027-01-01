using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Move to track (FR-S08) as one undo step: the notes leave the edited voice (<see cref="RollChangeCommand"/> with only removals) and are
/// written into the same voice of the other track (the roll's paste, <see cref="RollOperations.PasteAt"/>, so every note keeps its techniques and exact
/// values). If the second half is refused, the first is taken back and the song is as it was. <see cref="Placed"/> names the notes in their new track.
/// Every moved note must sound as it did (<paramref name="pitches"/>, in the order of the notes written), or the move is taken back and refused.
/// </summary>
public sealed class MoveNotesToTrackCommand(RollChangeCommand removal, RollChangeCommand? addition, int targetTrack, IReadOnlyList<int> pitches) : IEditCommand, IMovesNotesToTracks
{
    public string Description => "Move to track";

    public IReadOnlyList<int> TargetTracks => [targetTrack];

    /// <summary>Valid after Apply: the selection items of the notes in the other track.</summary>
    public IReadOnlyList<SelectedItem> Placed => addition?.Placed ?? [];

    public EditResult Apply(Score score)
    {
        var taken = removal.Apply(score);
        // Without an addition every moved note is in the other track already: the move only takes them out of this one.
        if (!taken.Success || addition is null)
        {
            return taken;
        }

        var written = addition.Apply(score);
        if (!written.Success)
        {
            removal.Undo(score);
            return written;
        }

        string problem = RollOperations.PitchProblem(score, addition.Placed, pitches);
        if (problem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(problem);
        }

        // What the notes lost there, such as a harmonic that does not ring on another tuning.
        string notice = addition.Notice.Length > 0 ? $"{RollOperations.TrackName(score, targetTrack)}: {addition.Notice}" : "";
        return new EditResult(true, notice, [.. taken.ChangedBars.Union(written.ChangedBars).Order()]);
    }

    public void Undo(Score score)
    {
        addition?.Undo(score);
        removal.Undo(score);
    }
}

/// <summary>
/// Copy to tracks as one undo step: the notes stay where they are and a copy of them is written into the same voice of each chosen track (the same paste as
/// Move to track). <paramref name="tracks"/> are the tracks (0-based) of <paramref name="additions"/>. If one track refuses, or a note would not sound as
/// it did (<paramref name="pitches"/>), the tracks written before it are taken back and the song is as it was.
/// </summary>
public sealed class CopyNotesToTracksCommand(IReadOnlyList<RollChangeCommand> additions, IReadOnlyList<int> tracks, IReadOnlyList<IReadOnlyList<int>> pitches) : IEditCommand
{
    public string Description => "Copy to tracks";

    public EditResult Apply(Score score)
    {
        var changedBars = new SortedSet<int>();
        var notices = new List<string>();
        for (int index = 0; index < additions.Count; index++)
        {
            var written = additions[index].Apply(score);
            string problem = written.Success ? RollOperations.PitchProblem(score, additions[index].Placed, pitches[index]) : "";
            if (!written.Success || problem.Length > 0)
            {
                UndoFirst(score, written.Success ? index + 1 : index);
                return EditResult.Refused($"{RollOperations.TrackName(score, tracks[index])}: {(written.Success ? problem : written.Message)}");
            }

            changedBars.UnionWith(written.ChangedBars);
            if (additions[index].Notice.Length > 0)
            {
                notices.Add($"{RollOperations.TrackName(score, tracks[index])}: {additions[index].Notice}");
            }
        }

        // What the copies lost there, such as a harmonic that does not ring on another tuning.
        return new EditResult(true, string.Join(" ", notices), [.. changedBars]);
    }

    public void Undo(Score score) => UndoFirst(score, additions.Count);

    private void UndoFirst(Score score, int count)
    {
        for (int index = count - 1; index >= 0; index--)
        {
            additions[index].Undo(score);
        }
    }
}

public static partial class RollOperations
{
    /// <summary>The track in a sentence: its name, or its number when it has none.</summary>
    internal static string TrackName(Score score, int track) =>
        string.IsNullOrEmpty(score.Tracks[track].Name) ? $"Track {track + 1}" : score.Tracks[track].Name;

    /// <summary>What <see cref="MoveToTrack"/> made: the command and the sentence that names what stays behind, or the sentence that says why not.</summary>
    public sealed record MoveResult(MoveNotesToTrackCommand? Command, string Refusal, string Skipped = "");

    /// <summary>What <see cref="CopyToTracks"/> made: the command, or the sentence that says why not.</summary>
    public sealed record CopyResult(CopyNotesToTracksCommand? Command, string Refusal, string Skipped = "");

    /// <summary>
    /// Copy to tracks: the selected notes are copied to their own voice of every track in <paramref name="targetTracks"/> (0-based), at the same time and the same
    /// sounding pitch, with the same refusals as <see cref="MoveToTrack"/> for each track. The notes themselves stay.
    /// </summary>
    public static CopyResult CopyToTracks(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, IReadOnlyList<int> targetTracks, int stepTicks = 0, GridTuplet tripletGrid = default)
    {
        if (targetTracks.Count == 0)
        {
            return new CopyResult(null, "Tick at least one track to copy to.");
        }

        string problem = targetTracks.Select(track => MoveProblem(score, model, track)).FirstOrDefault(found => found.Length > 0) ?? "";
        if (problem.Length > 0)
        {
            return new CopyResult(null, problem);
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return new CopyResult(null, chosen.Refusal);
        }

        var clipboard = CopyWithTupletGroups(score, model, chosen.Notes);
        var additions = new List<RollChangeCommand>();
        var tracks = new List<int>();
        var pitches = new List<IReadOnlyList<int>>();
        int joined = 0;
        foreach (int track in targetTracks.Distinct())
        {
            var pasted = PasteAt(RollModel.Build(score, track, 0, model.EditedVoice), clipboard, chosen.Notes.Min(note => note.WrittenStart), stepTicks: stepTicks, tripletGrid: tripletGrid);
            joined += pasted.Joined;
            if (pasted.IsAllThere)
            {
                continue;
            }

            if (pasted.Command is null)
            {
                return new CopyResult(null, $"{TrackName(score, track)}: {pasted.Refusal}");
            }

            additions.Add(pasted.Command);
            tracks.Add(track);
            pitches.Add(pasted.WrittenPitches);
        }

        return additions.Count == 0
            ? new CopyResult(null, "Those notes are in the chosen tracks already, so nothing was changed.")
            : new CopyResult(new CopyNotesToTracksCommand(additions, tracks, pitches), "", RollEditorKeys.JoinedMessage(chosen.Skips.Sentence(), JoinedSentence(joined)));
    }

    /// <summary>
    /// Move to another track (FR-S08): the selected notes go to their own voice of the track <paramref name="targetTrack"/> (0-based), at the same time and
    /// the same sounding pitch; on a stringed track a note keeps its string when its pitch plays there, else the nearest fret is chosen. Refused for a drum
    /// track (either side), the same track, a track that is not in the song, and when the notes do not fit the other track (a tuplet in its bars, no string for
    /// a pitch). Tuplet and grace notes of the selection stay where they are and are named.
    /// </summary>
    public static MoveResult MoveToTrack(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int targetTrack, int stepTicks = 0, GridTuplet tripletGrid = default)
    {
        string problem = MoveProblem(score, model, targetTrack);
        if (problem.Length > 0)
        {
            return new MoveResult(null, problem);
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return new MoveResult(null, chosen.Refusal);
        }

        var clipboard = CopyWithTupletGroups(score, model, chosen.Notes);
        var target = RollModel.Build(score, targetTrack, 0, model.EditedVoice);
        var pasted = PasteAt(target, clipboard, chosen.Notes.Min(note => note.WrittenStart), stepTicks: stepTicks, tripletGrid: tripletGrid);
        if (pasted.Command is null && !pasted.IsAllThere)
        {
            return new MoveResult(null, pasted.Refusal);
        }

        var removal = new RollChangeCommand(model.TrackIndex, model.StaffIndex, model.EditedVoice, [.. chosen.Notes.Select(note => note.Item)], [], "Move to track");
        string skipped = RollEditorKeys.JoinedMessage(chosen.Skips.Sentence(), JoinedSentence(pasted.Joined));
        return new MoveResult(new MoveNotesToTrackCommand(removal, pasted.Command, targetTrack, pasted.WrittenPitches), "", skipped);
    }

    /// <summary>
    /// "" when every written note sounds as the copied note it came from (same order); else the sentence that says one would not. Notes of the track that
    /// the paste lengthened or shortened are placed after those, and are not compared.
    /// </summary>
    internal static string PitchProblem(Score score, IReadOnlyList<SelectedItem> placed, IReadOnlyList<int> pitches)
    {
        for (int index = 0; index < placed.Count && index < pitches.Count; index++)
        {
            var beat = Selection.Find(score, placed[index].Position);
            var note = beat is null || placed[index].NoteKey is not { } key ? null : Selection.NoteByKey(beat, key);
            // A muted note has no pitch to compare.
            bool isMuted = note is not null && note.Beat.Voice.Bar.Staff.IsStringed && MovePlanner.IsDeadNote(note);
            if (note is null || (!isMuted && (int)note.RealValue != pitches[index]))
            {
                return "A note would not sound the same in that track, so nothing was changed.";
            }
        }

        return placed.Count >= pitches.Count ? "" : "A note would not sound the same in that track, so nothing was changed.";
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
