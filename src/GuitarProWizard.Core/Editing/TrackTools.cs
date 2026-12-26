using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where New part writes: the songs folder (asked when the tool runs, so a changed setting counts), the saver, and what the window does with the saved song (opens it).</summary>
public sealed record NewPartTarget(Func<string> SongsFolder, SongSaver Saver, Action<string> OpenSaved);

/// <summary>The run of the track tools: New track and New part have no settings, so no dialog; Sound change has one setting, the sound.</summary>
public static class TrackTools
{
    /// <summary>The group of the track tools in the Tools menus.</summary>
    public const string Group = "Drums and tracks";

    /// <summary>New track: copies the selected notes into a new track of the same song, as one undo step (<see cref="NewTrackCommand"/>); while the piano roll is open it copies the notes selected in the roll and selects the copies.</summary>
    public static EditResult RunNewTrack(EditorScreen screen, ToolValues values) =>
        screen.RollView is null ? screen.Apply(new NewTrackCommand(screen.Selection.Items)) : RollTrackTools.CopyToNewTrack(screen, values);

    /// <summary>New part: saves the selected music as a new song in the songs folder and has the window open it (<see cref="NewPart"/>). The open song does not change, so there is no undo step.</summary>
    public static EditResult RunNewPart(EditorScreen screen, ToolValues values)
    {
        if (screen.PartTarget is not { } target)
        {
            return EditResult.Refused("This window cannot save a new song.");
        }

        string problem = NewPart.Write(screen.Score, screen.Selection.Items, target.SongsFolder(), target.Saver, out string path, out string warning,
            screen.Review?.Check);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        target.OpenSaved(path);
        string saved = EditorSaving.SavedLine(path, false);
        return EditResult.Done([]) with { Message = warning.Length > 0 ? $"{saved} {warning}" : saved };
    }

    private const string SoundKey = "sound";

    /// <summary>The choice of the Sound change dialog that takes a bar's sound change off again.</summary>
    public const string BackToTrackSound = "Back to the track's sound";

    /// <summary>The setting of the Sound change dialog: one of the 128 sounds, or <see cref="BackToTrackSound"/>.</summary>
    public static IReadOnlyList<ToolField> SoundChangeFields { get; } =
    [
        ToolField.Choice(SoundKey, "Sound", InstrumentFamilies.SoundName(AddTrackChoices.DefaultProgram), [BackToTrackSound, .. InstrumentFamilies.SoundNames]).WithKeysThenNames("back"),
    ];

    /// <summary>Sound change: puts a change of sound at the start of the cursor's bar in the cursor's track (<see cref="SetSoundChangeCommand"/>), or takes the bar's change off (<see cref="RemoveSoundChangeCommand"/>); one undo step.</summary>
    public static EditResult RunSoundChange(EditorScreen screen, ToolValues values)
    {
        string chosen = values.Text(SoundKey);
        if (chosen == BackToTrackSound)
        {
            return screen.Apply(new RemoveSoundChangeCommand(screen.ActiveTrack, screen.Cursor.BarInSong));
        }

        var sound = AddTrackChoices.Find(chosen);
        bool isListed = sound is not null && sound.Family != InstrumentFamily.Drums;
        return isListed ? screen.Apply(new SetSoundChangeCommand(screen.ActiveTrack, screen.Cursor.BarInSong, sound!.Program)) : EditResult.Refused("Choose a sound from the list.");
    }

    /// <summary>The dialog opens with the sound the cursor's bar changes to, when it has a change.</summary>
    public static IReadOnlyList<(string Key, string Text)> SoundChangeStartWith(EditorScreen screen)
    {
        string problem = SoundChangeSpot.Find(screen.Score, screen.ActiveTrack, screen.Cursor.BarInSong, out _, out var change);
        return problem.Length == 0 && change is not null ? [(SoundKey, InstrumentFamilies.SoundName((int)change.Value))] : [];
    }

    /// <summary>The sentence under the setting: what the bar gets, or why it cannot.</summary>
    public static string SoundChangePreview(EditorScreen screen, ToolValues values)
    {
        string problem = SoundChangeSpot.Find(screen.Score, screen.ActiveTrack, screen.Cursor.BarInSong, out _, out var change);
        if (problem.Length > 0)
        {
            return problem;
        }

        string track = screen.Score.Tracks[screen.ActiveTrack].Name;
        int bar = screen.Cursor.BarInSong + 1;
        string chosen = values.Text(SoundKey);
        if (chosen == BackToTrackSound)
        {
            return change is null ? $"Bar {bar} has no sound change." : $"{track} goes back to the sound it had before bar {bar}.";
        }

        return $"{track} plays {chosen} from bar {bar} until the next sound change; the name is written above the bar.";
    }
}
