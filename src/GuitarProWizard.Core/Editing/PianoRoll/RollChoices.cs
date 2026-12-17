using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Two small choices of the roll's tool bar: the grid step the settings name, and the length of a note the Pencil adds.</summary>
public static class RollChoices
{
    public const string DefaultGridStepName = "1/16";

    private const int WholeTicks = 3840;
    private const int QuarterDivisor = 4;

    /// <summary>The grid step with this name (a list name, or a note value with a tuplet such as "1/16 5:4"); an unknown or missing name (an older settings file) gives the default, a 16th.</summary>
    public static RollGridStep GridStepNamed(string? name) =>
        RollGrid.Named(name) ?? RollGrid.Steps.First(step => step.Name == DefaultGridStepName);

    /// <summary>The Editor's current note length in ticks (a whole note is 3840); a double or quadruple whole note is 2 or 4 wholes.</summary>
    public static int PencilTicks(Duration length)
    {
        int divisor = (int)length;
        if (divisor < 0)
        {
            return WholeTicks * -divisor;
        }

        return WholeTicks / (divisor == 0 ? QuarterDivisor : divisor);
    }
}
