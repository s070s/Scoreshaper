namespace GuitarProWizard.Core.Settings;

/// <summary>One colour per track of the preview strip: the main colour, turned around the colour wheel for each next track.</summary>
public static class TrackHues
{
    /// <summary>A main colour whose strongest and weakest part differ by less than this is a grey: turning it changes nothing to see.</summary>
    private const int GreyReach = 40;

    private const double StepDegrees = 47;
    private const double FullTurn = 360;
    private const double HueSector = 60;

    public static Rgb Of(Rgb mainColour, bool isDark, int track)
    {
        Rgb start = mainColour;
        if (Strongest(start) - Weakest(start) < GreyReach)
        {
            start = isDark ? LookChoices.BlueOnDark : LookChoices.BlueOnLight;
        }

        return Turned(start, track * StepDegrees);
    }

    private static int Strongest(Rgb colour) => Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue));

    private static int Weakest(Rgb colour) => Math.Min(colour.Red, Math.Min(colour.Green, colour.Blue));

    /// <summary>The same colour with its hue turned by some degrees (brightness and strength stay, so it fits the theme).</summary>
    private static Rgb Turned(Rgb colour, double degrees)
    {
        if (degrees == 0)
        {
            return colour;
        }

        double red = colour.Red / 255.0;
        double green = colour.Green / 255.0;
        double blue = colour.Blue / 255.0;
        double highest = Math.Max(red, Math.Max(green, blue));
        double lowest = Math.Min(red, Math.Min(green, blue));
        double chroma = highest - lowest;
        double hue = highest == red ? ((green - blue) / chroma % 6)
            : highest == green ? ((blue - red) / chroma) + 2
            : ((red - green) / chroma) + 4;
        double turned = (((hue * HueSector) + degrees) % FullTurn + FullTurn) % FullTurn / HueSector;
        double second = chroma * (1 - Math.Abs((turned % 2) - 1));
        var (r, g, b) = (int)turned switch
        {
            0 => (chroma, second, 0.0),
            1 => (second, chroma, 0.0),
            2 => (0.0, chroma, second),
            3 => (0.0, second, chroma),
            4 => (second, 0.0, chroma),
            _ => (chroma, 0.0, second),
        };
        return new Rgb(ToByte(r + lowest), ToByte(g + lowest), ToByte(b + lowest));
    }

    private static byte ToByte(double fraction) => (byte)Math.Round(Math.Clamp(fraction, 0, 1) * 255);
}
