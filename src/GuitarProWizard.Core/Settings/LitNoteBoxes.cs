namespace GuitarProWizard.Core.Settings;

/// <summary>What a box of a sounding note is painted with.</summary>
public enum LitInk
{
    /// <summary>The strip's own ground.</summary>
    Ground,

    /// <summary>The text colour of the look.</summary>
    Text,

    /// <summary>The colour of the note's track.</summary>
    Track,
}

public readonly record struct LitBox(double Left, double Top, double Width, double Height, LitInk Ink);

/// <summary>
/// How a note that sounds is marked on the preview strip. No second colour stands out from both the strip and every note
/// colour, so the note gets a frame in the text colour, one screen pixel on every side.
/// </summary>
public static class LitNoteBoxes
{
    private const int FramePixels = 1;
    private const int GapPixels = 3;

    /// <summary>
    /// The boxes of one note, the lower one first, from its columns and rows in screen pixels (both ends included).
    /// With a contrast theme a gap of the strip's ground goes round a note wholly in the text colour.
    /// </summary>
    public static LitBox[] Of(int firstColumn, int lastColumn, int topRow, int bottomRow, double scale, bool isContrastTheme)
    {
        LitBox Grown(int pixels, LitInk ink) => new(
            (firstColumn - pixels) / scale, (topRow - pixels) / scale,
            (lastColumn - firstColumn + 1 + (2 * pixels)) / scale, (bottomRow - topRow + 1 + (2 * pixels)) / scale, ink);

        return isContrastTheme
            ? [Grown(GapPixels, LitInk.Ground), Grown(FramePixels, LitInk.Text)]
            : [Grown(FramePixels, LitInk.Text), Grown(0, LitInk.Track)];
    }
}
