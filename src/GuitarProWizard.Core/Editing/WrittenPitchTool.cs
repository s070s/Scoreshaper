using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Written pitch tool: how many semitones higher (or lower) the cursor's track is read than it sounds
/// (<see cref="SetWrittenPitchCommand"/>). Only the way the staff is drawn changes, never the notes.
/// </summary>
public static class WrittenPitchTool
{
    private const string SemitonesKey = "semitones";

    /// <summary>The settings of the Written pitch dialog: a number of semitones, so any transposing instrument can be set (B flat +2, alto saxophone +9, F horn +7, guitar +12).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(SemitonesKey, "Written higher than it sounds, in semitones", 0, -SetWrittenPitchCommand.MostSemitones, SetWrittenPitchCommand.MostSemitones),
    ];

    /// <summary>The dialog opens with the written pitch the cursor's track has now.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        screen.Score.Tracks[screen.ActiveTrack].IsPercussion ? [] : [(SemitonesKey, SetWrittenPitchCommand.Of(screen.Score.Tracks[screen.ActiveTrack]).ToString(CultureInfo.InvariantCulture))];

    /// <summary>Sets the written pitch of the cursor's track, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SetWrittenPitchCommand(screen.ActiveTrack, values.Int(SemitonesKey)));

    /// <summary>The sentence under the settings: how the track is read.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var track = screen.Score.Tracks[screen.ActiveTrack];
        if (track.IsPercussion)
        {
            return "A drum track has no written pitch.";
        }

        int semitones = values.Int(SemitonesKey);
        string how = semitones == 0 ? "at the pitch it sounds" : $"{SetWrittenPitchCommand.Words(semitones)} than it sounds";
        return $"{track.Name} is written {how}; the notes and the sound do not change.";
    }
}
