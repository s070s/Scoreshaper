namespace GuitarProWizard.Core.Settings;

/// <summary>WCAG contrast of two colours. The window only draws; the numbers live here so a test can pin them without a window.</summary>
public static class ContrastColours
{
    /// <summary>The contrast ratio of two opaque colours, 1 (same) to 21 (black on white).</summary>
    public static double Between(Rgb first, Rgb second)
    {
        double firstLuminance = Luminance(first);
        double secondLuminance = Luminance(second);
        double lighter = Math.Max(firstLuminance, secondLuminance);
        double darker = Math.Min(firstLuminance, secondLuminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double Luminance(Rgb colour) =>
        (0.2126 * Linear(colour.Red)) + (0.7152 * Linear(colour.Green)) + (0.0722 * Linear(colour.Blue));

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
