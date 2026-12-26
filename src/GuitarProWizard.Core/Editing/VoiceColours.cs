using SkiaSharp;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The four voice colours (VOI-002, CUS-016), drawn only on the screen: the score, the piano roll and the cursor. A Guitar Pro save keeps no voice
/// colour (STAGE3-WRITER-PROBE), so nothing here is ever written to or read from a song. Voice 1 keeps the usual colours of the theme (the ink of the
/// score, the note colour of the roll); voices 2 to 4 have one fixed colour each, in a darker shade for a light sheet and a lighter one for a dark sheet.
/// </summary>
public static class VoiceColours
{
    /// <summary>How many voices a staff has at most, so how many colours are told apart.</summary>
    public const int VoiceCount = 4;

    private const int LightestDarkSheet = 128;

    // Orange, green, purple. Small fret numbers need a contrast of 4.5 to 1, which no one colour has on both sheets (see the contrast test).
    private static readonly SKColor[] OnLightSheet =
    [
        new(0xA6, 0x5B, 0x00),
        new(0x1F, 0x7A, 0x3A),
        new(0x7D, 0x3C, 0x98),
    ];

    private static readonly SKColor[] OnDarkSheet =
    [
        new(0xFF, 0xA3, 0x33),
        new(0x5F, 0xCB, 0x80),
        new(0xC5, 0x8B, 0xE0),
    ];

    /// <summary>True when the sheet is dark, so the lighter shades are read on it (also right for the Windows high contrast looks).</summary>
    public static bool IsDarkSheet(SKColor sheet) => (sheet.Red + sheet.Green + sheet.Blue) / 3 < LightestDarkSheet;

    /// <summary>The colour of a voice (0 = voice 1), or null for voice 1, which keeps the theme's own colour. A voice past the fourth takes the fourth colour.</summary>
    public static SKColor? Of(int voiceIndex, bool isDarkSheet)
    {
        if (voiceIndex <= 0)
        {
            return null;
        }

        var shades = isDarkSheet ? OnDarkSheet : OnLightSheet;
        return shades[Math.Min(voiceIndex, VoiceCount - 1) - 1];
    }
}
