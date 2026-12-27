using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Pitch range tool: the lowest and highest note of the cursor's track (<see cref="TrackRanges"/>), or its instrument's
/// default again. The notes are not changed: those outside the range are drawn red, and an edit that leaves notes outside it warns and lists them. One undo step.
/// </summary>
public static class PitchRangeTool
{
    private const string ActionKey = "rangeAction";
    private const string LowKey = "low";
    private const string HighKey = "high";
    private const string SetRange = "Set the range";
    private const string UseDefault = "Use the instrument's default";

    /// <summary>The settings of the Pitch range dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ActionKey, "Range", SetRange, SetRange, UseDefault).WithKeys("set-range", "use-default"),
        ToolField.Pitch(LowKey, "Lowest note", "E2").ShownOnlyWhen(ActionKey, SetRange),
        ToolField.Pitch(HighKey, "Highest note", "E6").ShownOnlyWhen(ActionKey, SetRange),
    ];

    /// <summary>The dialog opens with the cursor's track range in the two note rows (nothing for a drum track, which has none), not the range typed last for any track.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        TrackRanges.Of(screen.Score.Tracks[screen.ActiveTrack]) is { } range ? [(LowKey, NoteNames.ToName(range.Low)), (HighKey, NoteNames.ToName(range.High))] : [];

    /// <summary>Gives the cursor's track the range, or its default, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new SetPitchRangeCommand(screen.ActiveTrack, RangeOf(values)));

    /// <summary>The sentence under the settings: the range the track gets and how many of its notes are outside it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var track = screen.Score.Tracks[screen.ActiveTrack];
        string drumProblem = SetPitchRangeCommand.DrumProblem(track);
        if (drumProblem.Length > 0)
        {
            return drumProblem;
        }

        // Only a drum track has no default range.
        var range = values.Text(ActionKey) == UseDefault ? TrackRanges.DefaultOf(track)! : RangeOf(values)!;
        string problem = range.Problem();
        if (problem.Length > 0)
        {
            return problem;
        }

        int outside = track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Count(note => !note.IsDead && !range.Contains((int)note.RealValue));
        string notes = outside == 0 ? "No note is outside it." : $"{outside} {(outside == 1 ? "note is" : "notes are")} outside it (drawn red).";
        string now = TrackRanges.Of(track) is { } current ? $"Now: {current.Words}. " : "";
        return $"{now}{track.Name}: {range.Words}. {notes}";
    }

    private static PitchRange? RangeOf(ToolValues values) => values.Text(ActionKey) == UseDefault ? null : new PitchRange(values.Pitch(LowKey), values.Pitch(HighKey));
}
