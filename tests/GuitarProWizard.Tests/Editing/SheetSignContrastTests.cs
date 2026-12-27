using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB9-C09-C05: the red bar number and the amber vibrato line read on the light and on the dark sheet.</summary>
public class SheetSignContrastTests
{
    private const double TextContrast = 4.5;
    private const double MarkContrast = 3;

    private static readonly SKColor LightSheet = new(0xFF, 0xFF, 0xFF);
    private static readonly SKColor DarkSheet = new(0x2B, 0x2B, 0x2B);

    private static double Luminance(SKColor colour)
    {
        static double Channel(byte value)
        {
            double part = value / 255.0;
            return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(colour.Red)) + (0.7152 * Channel(colour.Green)) + (0.0722 * Channel(colour.Blue));
    }

    private static double Contrast(SKColor first, SKColor second)
    {
        double lighter = Math.Max(Luminance(first), Luminance(second));
        double darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheRedBarNumber_ReadsAsText(bool isDarkSheet)
    {
        var red = EmptySpaceBarNumbers.RedFor(isDarkSheet);
        var colour = new SKColor((byte)red.R, (byte)red.G, (byte)red.B);

        Assert.True(Contrast(colour, isDarkSheet ? DarkSheet : LightSheet) >= TextContrast);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAmberVibratoLine_IsSeen(bool isDarkSheet)
    {
        var sheet = isDarkSheet ? DarkSheet : LightSheet;

        Assert.True(Contrast(RollSelectionPainter.VibratoHandleColour(sheet), sheet) >= MarkContrast);
    }
}
