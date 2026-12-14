namespace GuitarProWizard.Core.Editing;

/// <summary>Where New Part writes: the songs folder (asked when the tool runs, so a changed setting counts), the saver, and what the window does with the saved song (opens it).</summary>
public sealed record NewPartTarget(Func<string> SongsFolder, SongSaver Saver, Action<string> OpenSaved);

/// <summary>The run of the track tools (New Track, New Part); neither has settings, so neither has a dialog.</summary>
public static class TrackTools
{
    /// <summary>The group of the track tools in the Tools menus.</summary>
    public const string Group = "Drums and tracks";

    /// <summary>New Track: copies the selected notes into a new track of the same song, as one undo step (<see cref="NewTrackCommand"/>); while the piano roll is open it copies the notes selected in the roll and selects the copies.</summary>
    public static EditResult RunNewTrack(EditorScreen screen, ToolValues values) =>
        screen.RollView is null ? screen.Apply(new NewTrackCommand(screen.Selection.Items)) : RollTrackTools.CopyToNewTrack(screen, values);

    /// <summary>New Part: saves the selected music as a new song in the songs folder and has the window open it (<see cref="NewPart"/>). The open song does not change, so there is no undo step.</summary>
    public static EditResult RunNewPart(EditorScreen screen, ToolValues values)
    {
        if (screen.PartTarget is not { } target)
        {
            return EditResult.Refused("This window cannot save a new song.");
        }

        string problem = NewPart.Write(screen.Score, screen.Selection.Items, target.SongsFolder(), target.Saver, out string path, out string warning);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        target.OpenSaved(path);
        string saved = EditorSaving.SavedLine(path, false);
        return EditResult.Done([]) with { Message = warning.Length > 0 ? $"{saved} {warning}" : saved };
    }
}
