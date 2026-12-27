using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Change instrument tool: the cursor's track becomes a guitar, bass, ukulele, banjo or mandolin (<see cref="ChangeInstrumentCommand"/>).
/// Its sound, strings and tuning follow and every note keeps its pitch; the capo stays, or the reset line takes it off so the track has the instrument's defaults.
/// </summary>
public static class ChangeInstrumentTool
{
    private const string InstrumentKey = "instrument";
    private const string CapoKey = "capo";
    private const string KeepCapo = "Keep the capo";
    private const string ResetToDefaults = "Reset to the instrument's defaults (capo off)";

    /// <summary>The settings of the Change instrument dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(InstrumentKey, "Instrument", InstrumentSetups.All[0].Name, InstrumentSetups.All.Select(setup => setup.Name).ToList()).WithKeys([.. InstrumentSetups.All.Select(setup => setup.Name.ToLowerInvariant())]),
        ToolField.Choice(CapoKey, "Capo", KeepCapo, KeepCapo, ResetToDefaults).WithKeys("keep", "reset"),
    ];

    /// <summary>Changes the cursor's track to the chosen instrument, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        SetupOf(values) is { } setup
            ? screen.Apply(new ChangeInstrumentCommand(screen.ActiveTrack, setup, values.Text(CapoKey) == ResetToDefaults))
            : EditResult.Refused("Choose an instrument from the list.");

    /// <summary>The sentence under the settings: the strings and tuning the track gets, or why it cannot get them.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (SetupOf(values) is not { } setup)
        {
            return "Choose an instrument from the list.";
        }

        // The window says what the run would refuse, before OK.
        var command = new ChangeInstrumentCommand(screen.ActiveTrack, setup, values.Text(CapoKey) == ResetToDefaults);
        string problem = command.ProblemOf(screen.Score);
        if (problem.Length > 0)
        {
            return problem;
        }

        string notes = string.Join(" ", setup.LowToHigh.Select(NoteNames.ToName));
        return $"{screen.Score.Tracks[screen.ActiveTrack].Name} becomes a {setup.Name.ToLowerInvariant()}: {setup.LowToHigh.Length} strings ({notes}); the notes keep their pitch.";
    }

    private static InstrumentSetup? SetupOf(ToolValues values) => InstrumentSetups.Find(values.Text(InstrumentKey));
}
