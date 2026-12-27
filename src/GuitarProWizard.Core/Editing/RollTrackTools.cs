using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's tools for several tracks and for keyboards (FR-S08 Move to track, FR-S09 Copy to track, FR-S02 the sustain pedal)
/// as score tools (<see cref="EditorTools"/>). Like <see cref="RollNoteTools"/> each works on the active track as the roll edits it and is one undo step.
/// Move and Copy leave the new notes in their track selected; the roll shows them faintly until that track is active.
/// </summary>
public static class RollTrackTools
{
    private const string TrackKey = "track";
    private const string CopyKey = "copy";
    private const string TracksKey = "tracks";
    private const int FirstTrackNumber = 1;
    private const string ChooseTrack = "Choose the track the notes move to.";
    private const string TickTracks = "Tick the tracks the notes are copied to.";
    private const string NoPedalRange = "Select notes, or choose a stretch of time on the ruler, for the pedal.";

    /// <summary>
    /// The settings of Move to another track: a drop-down of the other tracks, by number and name (<see cref="SongChoices"/>); with Copy instead of move on, tick boxes
    /// for those tracks take its place, so one run copies to several tracks.
    /// </summary>
    public static IReadOnlyList<ToolField> MoveFields { get; } =
    [
        ToolField.Toggle(CopyKey, "Copy instead of move", false),
        ToolField.SongChoice(TrackKey, "Move to track").ShownOnlyWhen(values => !values.Flag(CopyKey)),
        ToolField.SongTicks(TracksKey, "Copy to tracks").ShownOnlyWhen(values => values.Flag(CopyKey)),
    ];

    /// <summary>The tracks the notes may move to, by number (counted from 1, in the order of the track list) and name: every track but the active one and the drum tracks.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SongChoices(EditorScreen screen)
    {
        var tracks = screen.Score.Tracks;
        var choices = Enumerable.Range(0, tracks.Count)
            .Where(index => index != screen.ActiveTrack && !RollDrumRows.IsDrumView(tracks[index].Staves[0]))
            .Select(index => $"{index + FirstTrackNumber}: {tracks[index].Name}")
            .ToList();
        return new Dictionary<string, IReadOnlyList<string>> { [TrackKey] = choices, [TracksKey] = choices };
    }

    /// <summary>The dialog opens on the first track the notes may move to, not the track typed last (that one may be the active track now).</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        SongChoices(screen)[TrackKey] is { Count: > 0 } choices ? [(TrackKey, choices[0])] : [];

    /// <summary>
    /// Move to another track: the selected notes leave the active track and go to the chosen track, one undo step; the notes in their new track are the selection.
    /// With Copy instead of move on, the notes stay and a copy goes to every ticked track (<see cref="CopyToTracks"/>).
    /// </summary>
    public static EditResult MoveToTrack(EditorScreen screen, ToolValues values)
    {
        if (values.Flag(CopyKey))
        {
            return CopyToTracks(screen, values);
        }

        int target = TargetTrack(values);
        if (target < 0)
        {
            return EditResult.Refused(ChooseTrack);
        }

        var model = RollNoteTools.ModelOf(screen);
        var made = RollOperations.MoveToTrack(
            screen.Score, model, RollNoteTools.SelectedItems(screen, model), target, screen.RollGridChoice.Ticks, screen.RollGridChoice.Tuplet);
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
        return Naming(result, made.Skipped);
    }

    private static EditResult CopyToTracks(EditorScreen screen, ToolValues values)
    {
        var targets = TickedTracks(values);
        if (targets.Count == 0)
        {
            return EditResult.Refused(TickTracks);
        }

        var model = RollNoteTools.ModelOf(screen);
        var made = RollOperations.CopyToTracks(
            screen.Score, model, RollNoteTools.SelectedItems(screen, model), targets, screen.RollGridChoice.Ticks, screen.RollGridChoice.Tuplet);
        return made.Command is { } command ? Naming(screen.Apply(command), made.Skipped) : EditResult.Refused(made.Refusal);
    }

    /// <summary>A success with the sentence that names the notes that stayed behind.</summary>
    private static EditResult Naming(EditResult result, string skipped) => result.Success && skipped.Length > 0 ? result with { Message = RollEditorKeys.JoinedMessage(result.Message, skipped) } : result;

    /// <summary>The sentence under the Move settings: how many notes go to which track.</summary>
    public static string PreviewMove(EditorScreen screen, ToolValues values)
    {
        var model = RollNoteTools.ModelOf(screen);
        var chosen = RollOperationSupport.Choose(screen.Score, RollNoteTools.SelectedItems(screen, model), model, keepsWholeTuplets: true);
        int count = chosen.Notes.Count;
        int target = TargetTrack(values);
        if (count == 0)
        {
            return chosen.Refusal;
        }

        if (values.Flag(CopyKey))
        {
            int tracks = TickedTracks(values).Count;
            return tracks == 0 ? TickTracks : $"{RollOperationSupport.Plural(count, "note", "is", "are")} copied to {tracks} {(tracks == 1 ? "track" : "tracks")}.";
        }

        return target >= 0 && target < screen.Score.Tracks.Count
            ? $"{RollOperationSupport.Plural(count, "note", "moves", "move")} to track {target + FirstTrackNumber} ({screen.Score.Tracks[target].Name})."
            : ChooseTrack;
    }

    /// <summary>The places (from 0) of the tracks ticked in the tick boxes: the numbers of the text, each a track of the song; a number that is no track counts too, so the copy names it and refuses.</summary>
    private static List<int> TickedTracks(ToolValues values) =>
        [.. values.Text(TracksKey).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number - FirstTrackNumber : -1)
            .Where(track => track >= 0)];

    /// <summary>The place (from 0) of the track the setting names: its text starts with the track number ("2: Bass", or just "2"); -1 when it does not.</summary>
    private static int TargetTrack(ToolValues values)
    {
        string digits = new([.. values.Text(TrackKey).Trim().TakeWhile(char.IsAsciiDigit)]);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= FirstTrackNumber ? number - FirstTrackNumber : -1;
    }

    /// <summary>
    /// New track while the piano roll is open (<see cref="TrackTools.RunNewTrack"/>): <see cref="NewTrackCommand"/> on the notes selected in the roll, one undo step. The copied notes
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

        // A held note is one note in the roll: every piece of it is copied, else it would end at the first tie.
        var copied = SkipRules.WithTiedPieces(screen.Score, [.. notes.Select(note => note.Item)]);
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
