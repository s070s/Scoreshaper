using System.Windows;
using System.Windows.Media;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.App;

/// <summary>
/// Fills the piano roll's colours from the window's theme (the score colours of AppLook), so the roll is light, dark or high
/// contrast as the score is (BR-GF8 to GF11). Notes are drawn in the score's ink, the selection in the accent colour.
/// </summary>
internal static class PianoRollColours
{
    private const double BlackKeyRowStrength = 0.06;
    private const double RulerStrength = 0.1;
    private const double GridBarStrength = 0.55;
    private const double GridBeatStrength = 0.28;
    private const double GridStepStrength = 0.12;
    private const double NoteBorderStrength = 0.45;
    private const double KeyBlackStrength = 0.82;
    private const int LightestDarkSheet = 128;

    /// <summary>The colours for the theme now in force; call it again when AppLook says the score colours changed.</summary>
    public static RollColours Current()
    {
        if (SystemParameters.HighContrast)
        {
            return HighContrast();
        }

        var sheet = ColourOf("ScoreSheetBrush");
        var ink = ColourOf("ScoreNoteBrush");
        var fallback = IsDark(sheet) ? RollColours.Dark : RollColours.Light;
        return fallback with
        {
            Sheet = sheet,
            BlackKeyRow = Mix(sheet, ink, BlackKeyRowStrength),
            GridBar = Mix(sheet, ink, GridBarStrength),
            GridBeat = Mix(sheet, ink, GridBeatStrength),
            GridStep = Mix(sheet, ink, GridStepStrength),
            Note = ink,
            NoteBorder = Mix(ink, sheet, NoteBorderStrength),
            NoteText = sheet,
            Selected = ColourOf("ScoreCursorBoxBrush"),
            Unsure = ColourOf("ScoreUnsureBrush"),
            KeyWhite = sheet,
            KeyBlack = Mix(sheet, ink, KeyBlackStrength),
            KeyText = ink,
            Ruler = Mix(sheet, ink, RulerStrength),
            RulerText = ink,
            Marker = ColourOf("ScorePlayingBrush"),
        };
    }

    /// <summary>High contrast: only the system's window, text, highlight and grey-text colours, with no tints between them.</summary>
    private static RollColours HighContrast()
    {
        var window = Skia(SystemColors.WindowColor);
        var text = Skia(SystemColors.WindowTextColor);
        var grey = Skia(SystemColors.GrayTextColor);
        var highlight = Skia(SystemColors.HighlightColor);
        return new RollColours(
            Sheet: window,
            BlackKeyRow: window,
            GridBar: text,
            GridBeat: grey,
            GridStep: grey,
            Note: text,
            NoteBorder: text,
            NoteText: window,
            Selected: highlight,
            OutOfRange: Skia(SystemColors.HotTrackColor),
            Unsure: Skia(SystemColors.HotTrackColor),
            KeyWhite: window,
            KeyBlack: text,
            KeyText: text,
            Ruler: window,
            RulerText: text,
            Marker: highlight)
        {
            ScaleRow = highlight,
            MarksScaleWithLines = true,
        };
    }

    private static bool IsDark(SKColor colour) => (colour.Red + colour.Green + colour.Blue) / 3 < LightestDarkSheet;

    /// <summary>The colour that is <paramref name="strength"/> of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static SKColor Mix(SKColor from, SKColor to, double strength)
    {
        byte Between(byte start, byte end) => (byte)Math.Round(start + ((end - start) * strength));
        return new SKColor(Between(from.Red, to.Red), Between(from.Green, to.Green), Between(from.Blue, to.Blue));
    }

    private static SKColor ColourOf(string key)
    {
        var brush = (SolidColorBrush)Application.Current.Resources[key];
        Color colour = brush.Color;
        return new SKColor(colour.R, colour.G, colour.B);
    }

    private static SKColor Skia(Color colour) => new(colour.R, colour.G, colour.B);
}
