using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The size of the Editor's music at 100 %, taken from Guitar Pro 8's page view: a sheet 795 pixels wide with a 37-pixel margin
/// inside, centred in the area, a five-line staff 30 pixels high (22 bars of eighths: 3 bars a line, about 110 pixels per staff and
/// tab). The music is drawn smaller than alphaTab's own size, so more bars fit and the eye takes in a line at once.
/// </summary>
public static class EditorSheet
{
    /// <summary>The sheet's width at 100 %, in screen pixels (device-independent).</summary>
    public const double WidthPixels = 795;

    /// <summary>The empty space inside the sheet on each side, in screen pixels at 100 %.</summary>
    public const double InnerMarginPixels = 37;

    /// <summary>The height of a five-line staff at 100 %, in screen pixels.</summary>
    public const double StaffHeightPixels = 30;

    /// <summary>How tightly alphaTab packs the notes of a bar (its default is 1); lower gives narrower bars, as in Guitar Pro.</summary>
    public const double StretchForce = 0.8;

    /// <summary>alphaTab's drawing units per screen pixel at 100 %: its staff drawn 30 pixels high.</summary>
    public static readonly double BaseScale = StaffHeightPixels / SheetRenderer.StaffHeight;

    /// <summary>The sheet's width in alphaTab's drawing units: the page width the Editor draws at (the inner margins are alphaTab's padding).</summary>
    public static double WidthUnits => WidthPixels / BaseScale;

    /// <summary>The inner margin in drawing units.</summary>
    public static double InnerMarginUnits => InnerMarginPixels / BaseScale;

    /// <summary>The width the bars of a full line share, in drawing units: the sheet less its two inner margins.</summary>
    public static double BarsWidthUnits => WidthUnits - (2 * InnerMarginUnits);

    /// <summary>The space above and below each line of music, in drawing units (alphaTab's default is 10 each).</summary>
    public const double SystemPadding = 1;

    /// <summary>The distance between two tab lines, in drawing units (alphaTab's default is 13).</summary>
    public const double TabLineSpacing = 11;

    /// <summary>The space above the first line, in drawing units (alphaTab's padding; the Editor leaves it out when placing the lines).</summary>
    private const double TopPaddingUnits = 35;

    /// <summary>Guitar Pro's closer spacing on the Editor's own settings (exports keep alphaTab's): the sheet's inner margin, less room around each line, closer tab lines.</summary>
    public static void Tighten(AlphaTab.DisplaySettings display)
    {
        display.Padding = [InnerMarginUnits, TopPaddingUnits];
        display.SystemPaddingTop = SystemPadding;
        display.SystemPaddingBottom = SystemPadding;
        display.Resources.EngravingSettings.TabLineSpacing = TabLineSpacing;
    }
}
