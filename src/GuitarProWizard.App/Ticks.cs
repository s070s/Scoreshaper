using System.Windows.Controls.Primitives;

namespace GuitarProWizard.App;

/// <summary>The one way to follow a tick box that is made in code.</summary>
internal static class Ticks
{
    /// <summary>
    /// Runs the action when the box is ticked or unticked in any way. Click alone misses a tick set through UI Automation (the Toggle that voice
    /// control and other assistive tools use), so what stands behind the box did not follow such a tick.
    /// </summary>
    public static void WhenTicked(ToggleButton box, Action changed)
    {
        box.Checked += (sender, eventArgs) => changed();
        box.Unchecked += (sender, eventArgs) => changed();
    }
}
