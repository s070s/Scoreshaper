namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Adds up what a mouse wheel or a touchpad sends into whole notches: a touchpad sends small steps, which count once together they
/// are a notch. What is left over is kept for the next event, until the <paramref name="mode"/> (the keys held) changes.
/// </summary>
public sealed class WheelNotches
{
    public const int NotchSize = 120;

    private int rest;
    private object? lastMode;

    /// <summary>The whole notches reached with this delta, with its sign; 0 while less than one has come together.</summary>
    public int Add(int delta, object? mode = null)
    {
        if (!Equals(mode, lastMode))
        {
            Reset();
            lastMode = mode;
        }

        rest += delta;
        int notches = rest / NotchSize;
        rest -= notches * NotchSize;
        return notches;
    }

    public void Reset() => rest = 0;
}
