namespace GuitarProWizard.Core.Help;

/// <summary>Whether the Log page follows new lines: only for a reader who stands at the end.</summary>
public static class LogFollow
{
    /// <summary>The log list counts in lines, not in pixels.</summary>
    private const double OneLine = 1;

    /// <summary>True when the last line is in view, or all but it is, and for a list shorter than the page.</summary>
    public static bool IsAtEnd(double offset, double page, double whole) => offset + page >= whole - OneLine;
}
