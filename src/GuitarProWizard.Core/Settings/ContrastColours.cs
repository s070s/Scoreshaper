namespace GuitarProWizard.Core.Settings;

/// <summary>
/// WCAG contrast of two colours, and the one colour rule built on it: the colour of a lit note in the preview strip. The window
/// only draws; the numbers live here so a test can pin them without a window.
/// </summary>
public static class ContrastColours
{
    /// <summary>Text needs 4.5:1; large text and the parts of a control that show where it is need 3:1 (WCAG 1.4.3 and 1.4.11).</summary>
    public const double MinimumTextContrast = 4.5;
    public const double MinimumGraphicContrast = 3.0;

    private const double BlendStep = 0.06;
    private const int MaximumSteps = 20;
    private static readonly Rgb Black = new(0, 0, 0);
    private static readonly Rgb White = new(255, 255, 255);

    /// <summary>The contrast ratio of two opaque colours, 1 (same) to 21 (black on white).</summary>
    public static double Between(Rgb first, Rgb second)
    {
        double firstLuminance = Luminance(first);
        double secondLuminance = Luminance(second);
        double lighter = Math.Max(firstLuminance, secondLuminance);
        double darker = Math.Min(firstLuminance, secondLuminance);
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>A colour with a strength (0 to 255) laid over an opaque colour, as the theme's see-through fills are.</summary>
    public static Rgb Over(Rgb top, byte alpha, Rgb bottom)
    {
        double strength = alpha / 255.0;
        return new Rgb(Mix(top.Red, bottom.Red, strength), Mix(top.Green, bottom.Green, strength), Mix(top.Blue, bottom.Blue, strength));
    }

    /// <summary>
    /// The colour of a lit note: the main colour, moved toward black (dark window) or white (light window) until it is 3:1
    /// against the note colour it lights, as long as it stays 3:1 against the strip's background. A colour that already has
    /// both stays as it is.
    /// </summary>
    public static Rgb LitNote(Rgb mainColour, Rgb noteColour, Rgb background, bool isDark)
    {
        Rgb target = isDark ? Black : White;
        Rgb lit = mainColour;
        for (int step = 0; step < MaximumSteps && Between(lit, noteColour) < MinimumGraphicContrast; step++)
        {
            Rgb next = new(Move(lit.Red, target.Red), Move(lit.Green, target.Green), Move(lit.Blue, target.Blue));
            if (Between(next, background) < MinimumGraphicContrast)
            {
                break;
            }

            lit = next;
        }

        return lit;
    }

    private static double Luminance(Rgb colour) =>
        (0.2126 * Linear(colour.Red)) + (0.7152 * Linear(colour.Green)) + (0.0722 * Linear(colour.Blue));

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static byte Mix(byte top, byte bottom, double strength) => (byte)Math.Round((top * strength) + (bottom * (1 - strength)));

    private static byte Move(byte from, byte to) => (byte)Math.Round(from + ((to - from) * BlendStep));
}
