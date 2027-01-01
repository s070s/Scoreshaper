using AlphaTab.Model;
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

        // Said first: the Demo must not ask for a songs folder or another selection and then refuse to save.
        if (target.Saver.IsDemo)
        {
            return EditResult.Refused(SongSaver.DemoMessage);
        }

        string problem = NewPart.Write(screen.Score, screen.Selection.Items, target.SongsFolder(), target.Saver, out string path, out string warning,
            screen.Review?.Check, screen.SongPath());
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
        string problem = SoundChangeSpot.Find(screen.Score, screen.ActiveTrack, screen.Cursor.BarInSong, out var changes);
        return problem.Length == 0 && changes.Count > 0 ? [(SoundKey, InstrumentFamilies.SoundName((int)changes[0].Mark.Value))] : [];
    }

    /// <summary>The sentence under the setting: what the bar gets, or why it cannot.</summary>
    public static string SoundChangePreview(EditorScreen screen, ToolValues values)
    {
        int barIndex = screen.Cursor.BarInSong;
        string problem = SoundChangeSpot.Find(screen.Score, screen.ActiveTrack, barIndex, out var changes);
        if (problem.Length > 0)
        {
            return problem;
        }

        var track = screen.Score.Tracks[screen.ActiveTrack];
        int bar = barIndex + 1;
        string chosen = values.Text(SoundKey);
        bool isBack = chosen == BackToTrackSound;
        if (barIndex == 0 && (!isBack || changes.Count == 0))
        {
            return SoundChangeSpot.FirstBarProblem;
        }

        if (isBack)
        {
            return changes.Count == 0 ? $"Bar {bar} has no sound change." : TakenOffSentence(track.Name, bar, changes);
        }

        return $"{track.Name} plays {chosen} from bar {bar} until {EndOf(track, barIndex, chosen)}; the name is written above the bar.";
    }

    private static string TakenOffSentence(string track, int bar, List<(Beat Beat, Automation Mark)> changes)
    {
        var beats = changes.Select(change => EditorToolbar.BeatNumber(change.Beat)).Distinct().ToList();
        if (beats[0] == 1)
        {
            return $"{track} goes back to the sound it had before bar {bar}.";
        }

        return beats.Count == 1 ? $"The change on beat {beats[0]} is taken off." : $"The changes on beats {string.Join(" and ", beats)} are taken off.";
    }

    /// <summary>Where the chosen sound ends: at the first change behind the bar's start that goes to another sound.</summary>
    private static string EndOf(Track track, int barIndex, string chosen)
    {
        var (_, _, behind) = SoundChangeSpot.AtBarStart(track, barIndex);
        var next = behind.FirstOrDefault(change => InstrumentFamilies.SoundName((int)change.Mark.Value) != chosen);
        if (next.Beat is null)
        {
            return "the next sound change";
        }

        int nextBar = (int)next.Beat.Voice.Bar.Index;
        return nextBar == barIndex
            ? $"beat {EditorToolbar.BeatNumber(next.Beat)} of this bar, which changes to {InstrumentFamilies.SoundName((int)next.Mark.Value)}"
            : $"bar {nextBar + 1}";
    }
}
