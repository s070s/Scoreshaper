namespace GuitarProWizard.Core.Help;

/// <summary>
/// The second press of a double click on a button must not reach whatever stands at that place by then (the gear opens
/// All settings, whose Done button lies on the gear).
/// </summary>
public static class SecondPress
{
    /// <summary>How far the mouse may move, in screen pixels, and still count as the same place.</summary>
    public const double NearPixels = 4;

    /// <summary>True when a press is the second half of a double click on a button and lands on anything else.</summary>
    public static bool IsSwallowed(bool firstHitButton, bool isSameButton, TimeSpan sinceFirst, TimeSpan doubleClickTime, double movedAcross, double movedDown) =>
        firstHitButton && !isSameButton && sinceFirst <= doubleClickTime && Math.Abs(movedAcross) <= NearPixels && Math.Abs(movedDown) <= NearPixels;
}
