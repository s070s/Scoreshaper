using SkiaSharp;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The four voice colours (VOI-002, CUS-016), drawn only on the screen: the score, the piano roll and the cursor. A Guitar Pro save keeps no voice
/// colour (STAGE3-WRITER-PROBE), so nothing here is ever written to or read from a song. Voice 1 keeps the usual colours of the theme (the ink of the
/// score, the note colour of the roll); voices 2 to 4 have one fixed colour each, chosen to read on both the light and the dark sheet.
/// </summary>
public static class VoiceColours
{
    /// <summary>How many voices a staff has at most, so how many colours are told apart.</summary>
    public const int VoiceCount = 4;

    // Orange, green, purple: dark enough to read on a white sheet and light enough for a dark grey one (see the contrast test).
    private static readonly SKColor[] ExtraVoices =
    [
        new(0xE0, 0x7B, 0x00),
        new(0x2E, 0x9E, 0x4F),
        new(0x9B, 0x59, 0xB6),
    ];

    /// <summary>The colour of a voice (0 = voice 1), or null for voice 1, which keeps the theme's own colour. A voice past the fourth takes the fourth colour.</summary>
    public static SKColor? Of(int voiceIndex) =>
        voiceIndex <= 0 ? null : ExtraVoices[Math.Min(voiceIndex, VoiceCount - 1) - 1];
}
