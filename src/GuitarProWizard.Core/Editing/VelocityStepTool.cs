using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Increase velocity and Decrease velocity: no window; the selected notes get louder or softer by the velocity step of the Settings page
/// (<see cref="EditorSettings.VelocityStep"/>, 10 at first) as one <see cref="ChangeVelocityCommand"/> in points, kept to 1-127. The same two work in the
/// score and in the piano roll, which share the selection.
/// </summary>
public static class VelocityStepTool
{
    public static EditResult RunIncrease(EditorScreen screen, ToolValues values) => Run(screen, 1);

    public static EditResult RunDecrease(EditorScreen screen, ToolValues values) => Run(screen, -1);

    private static EditResult Run(EditorScreen screen, int direction)
    {
        int step = Math.Clamp(screen.VelocityStep(), EditorSettings.LeastVelocityStep, EditorSettings.MostVelocityStep);
        return screen.Apply(new ChangeVelocityCommand(screen.Selection.Items, direction * step, false));
    }
}
