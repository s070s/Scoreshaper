using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Every colour the piano roll painter uses. The App fills one from the window's theme (AppLook); <see cref="Light"/> and
/// <see cref="Dark"/> are plain defaults for tests and for a first start. Core does not know WPF, so colours are Skia colours.
/// </summary>
public sealed record RollColours(
    SKColor Sheet,
    SKColor BlackKeyRow,
    SKColor GridBar,
    SKColor GridBeat,
    SKColor GridStep,
    SKColor Note,
    SKColor NoteBorder,
    SKColor NoteText,
    SKColor Selected,
    SKColor OutOfRange,
    SKColor Unsure,
    SKColor KeyWhite,
    SKColor KeyBlack,
    SKColor KeyText,
    SKColor Ruler,
    SKColor RulerText,
    SKColor Marker)
{
    /// <summary>The colour of left-hand notes on a keyboard track (FR-S03), the notes below middle C; a warm orange that reads on the light and the dark sheet.</summary>
    public SKColor LeftHand { get; init; } = new(214, 120, 40);

    /// <summary>The colour of the sustain pedal bar under the notes of a keyboard track (FR-S01).</summary>
    public SKColor Pedal { get; init; } = new(110, 150, 120);

    /// <summary>The mark of the rows that belong to the scale: a light tint (FR-I01).</summary>
    public SKColor ScaleRow { get; init; } = new(70, 140, 230, 40);

    /// <summary>A contrast theme: a fill cannot be strong enough and leave the notes clear, so a scale row gets a line along its lower edge.</summary>
    public bool MarksScaleWithLines { get; init; }

    /// <summary>A white sheet with light grey black-key rows (BR-GF10).</summary>
    public static RollColours Light { get; } = new(
        Sheet: new SKColor(255, 255, 255),
        BlackKeyRow: new SKColor(238, 238, 244),
        GridBar: new SKColor(140, 140, 150),
        GridBeat: new SKColor(200, 200, 208),
        GridStep: new SKColor(228, 228, 234),
        Note: new SKColor(46, 120, 200),
        NoteBorder: new SKColor(20, 60, 120),
        NoteText: new SKColor(255, 255, 255),
        Selected: new SKColor(240, 120, 0),
        OutOfRange: new SKColor(210, 40, 40),
        Unsure: new SKColor(200, 150, 0),
        KeyWhite: new SKColor(252, 252, 252),
        KeyBlack: new SKColor(40, 40, 44),
        KeyText: new SKColor(60, 60, 60),
        Ruler: new SKColor(234, 234, 240),
        RulerText: new SKColor(40, 40, 40),
        Marker: new SKColor(190, 70, 30));

    /// <summary>A dark grey sheet whose black-key rows are slightly darker (BR-GF10).</summary>
    public static RollColours Dark { get; } = new(
        Sheet: new SKColor(40, 40, 46),
        BlackKeyRow: new SKColor(30, 30, 35),
        GridBar: new SKColor(125, 125, 135),
        GridBeat: new SKColor(78, 78, 88),
        GridStep: new SKColor(56, 56, 63),
        Note: new SKColor(90, 160, 235),
        NoteBorder: new SKColor(25, 55, 95),
        NoteText: new SKColor(15, 20, 30),
        Selected: new SKColor(255, 176, 64),
        OutOfRange: new SKColor(235, 75, 75),
        Unsure: new SKColor(230, 190, 60),
        KeyWhite: new SKColor(206, 206, 210),
        KeyBlack: new SKColor(24, 24, 28),
        KeyText: new SKColor(30, 30, 34),
        Ruler: new SKColor(52, 52, 60),
        RulerText: new SKColor(222, 222, 228),
        Marker: new SKColor(255, 150, 100));
}
