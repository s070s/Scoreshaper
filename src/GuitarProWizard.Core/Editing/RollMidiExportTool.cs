using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Where Export selection MIDI writes: the window's file dialog (null when the musician cancels) and the saver. The window sets it; null where
/// nothing can be saved (the tool then says so).
/// </summary>
/// <param name="PickPath">Asks for the .mid file to write, starting with the suggested name; returns the path, or null on Cancel.</param>
/// <param name="ConfirmForGood">Asks before a file is replaced on a drive without a Recycle Bin; true for yes. Null asks nothing, so such a file stays.</param>
/// <param name="Written">Told the path of a file that was written.</param>
public sealed record MidiExportTarget(Func<string, string?> PickPath, SongSaver Saver, Func<string, bool>? ConfirmForGood = null, Action<string>? Written = null);

/// <summary>
/// Export selection MIDI (FR-O03, O10, O21, O22): one tool with a window of three choices. The window is the tools dialog, which keeps the last choices
/// of each tool (FR-O21); the roll's right-click menu and the Tools menu open it. The tool changes no music and makes no undo step.
/// </summary>
public static class RollMidiExportTool
{
    public const string RangeKey = "range";
    public const string TracksKey = "tracks";
    public const string NotesOnlyKey = "notes-only";

    public const string SelectedNotesChoice = "The selected notes";
    public const string TimeSelectionChoice = "The time selection";
    public const string ActiveTrackChoice = "The active track";
    public const string SelectionTracksChoice = "The tracks of the selection";
    public const string AllTracksChoice = "All tracks";

    /// <summary>Which notes, which tracks (the active track to begin with), and whether to leave the bends out.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(RangeKey, "Write", SelectedNotesChoice, SelectedNotesChoice, TimeSelectionChoice).WithKeys("selected-notes", "time-selection"),
        ToolField.Choice(TracksKey, "Tracks", ActiveTrackChoice, ActiveTrackChoice, SelectionTracksChoice, AllTracksChoice).WithKeys("active-track", "selection-tracks", "all-tracks"),
        ToolField.Toggle(NotesOnlyKey, "Leave out bends", false).Explained("Writes the notes only, without the bend curves."),
    ];

    /// <summary>The choices of the window as the export's options.</summary>
    public static RollMidiExportOptions OptionsOf(ToolValues values) => new(
        values.Text(RangeKey) == TimeSelectionChoice ? RollMidiExportRange.TimeSelection : RollMidiExportRange.SelectedNotes,
        values.Text(TracksKey) switch
        {
            SelectionTracksChoice => RollMidiExportTracks.SelectionTracks,
            AllTracksChoice => RollMidiExportTracks.AllTracks,
            _ => RollMidiExportTracks.ActiveTrack,
        },
        values.Flag(NotesOnlyKey));

    /// <summary>Builds the song of the chosen notes, asks for the file, and writes it; every refusal is one plain sentence, and the Demo refuses before it asks for a file.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        if (screen.MidiExportTarget is not { } target)
        {
            return EditResult.Refused("This window cannot save a MIDI file.");
        }

        if (target.Saver.IsDemo)
        {
            return EditResult.Refused(SongSaver.DemoMessage);
        }

        var options = OptionsOf(values);
        var part = RollMidiExport.Build(screen.Score, screen.Selection.Items, screen.RollView?.TimeSelection, screen.ActiveTrack, options, out string problem, out var bars);
        if (part is null)
        {
            return EditResult.Refused(problem);
        }

        string? path = target.PickPath(RollMidiExport.SuggestedName(EditorAudioExport.ExportName(screen.SongPath(), screen.Score.Title), bars));
        if (path is null)
        {
            return EditResult.Done([]);
        }

        // The file window asked "replace?" already. Where the old file cannot go to the Recycle Bin, the person also has to agree that it is gone.
        bool isGoneForGood = File.Exists(path) && !target.Saver.HasRecycleBin(path);
        if (isGoneForGood && target.ConfirmForGood?.Invoke(EditorFileActions.ReplaceQuestion(path, hasBin: false)) == false)
        {
            return EditResult.Done([]);
        }

        problem = target.Saver.Save(part, path, new SaveOptions(ConfirmedForGood: isGoneForGood && target.ConfirmForGood is not null));
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        target.Written?.Invoke(path);
        return EditResult.Done([]) with { Message = EditorSaving.SavedLine(path, isCopy: false, isPicked: true) };
    }
}
