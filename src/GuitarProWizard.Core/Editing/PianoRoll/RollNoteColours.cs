using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What decides the colour of a note bar in the roll (FR-K24, FR-Q02). The view only; the song never changes.</summary>
public enum RollNoteColourMode
{
    /// <summary>The usual note colour, darker the louder the note is (the default).</summary>
    Velocity,

    /// <summary>Each of the twelve note names (C, C#, D ...) has its own colour, so every octave of a note looks alike.</summary>
    Pitch,

    /// <summary>Each guitar or bass string has its own colour (FR-Q02); a note without a string keeps the usual colour.</summary>
    String,

    /// <summary>The controller is the pitch wheel: the more a note bends, the more it takes the marker colour.</summary>
    Controller,
}

/// <summary>
/// The colours of the note colouring modes (FR-K24, FR-Q02). Every mode has one colour set for a light sheet and one for a dark one, like
/// <see cref="RollTrackColours"/>, so the notes stay clearly apart from the sheet and their labels stay readable on the light, the dark and the
/// plain white and black sheets of high contrast. The painter still mixes the colour with the sheet by the note's velocity (BR-GF8).
/// </summary>
public static class RollNoteColours
{
    private const int LightestDarkSheet = 128;
    private const int NotesInOctave = 12;
    private const int FullControllerSemitones = 2;

    // Twelve hues, one per note name, all away from the notes' blue and from the selection's orange.
    private static readonly SKColor[] PitchOnLightSheet =
    [
        new(149, 63, 35),
        new(149, 120, 35),
        new(120, 149, 35),
        new(63, 149, 35),
        new(35, 149, 63),
        new(35, 149, 120),
        new(35, 120, 149),
        new(35, 63, 149),
        new(63, 35, 149),
        new(120, 35, 149),
        new(149, 35, 120),
        new(149, 35, 63),
    ];

    private static readonly SKColor[] PitchOnDarkSheet =
    [
        new(228, 154, 129),
        new(228, 203, 129),
        new(203, 228, 129),
        new(154, 228, 129),
        new(129, 228, 154),
        new(129, 228, 203),
        new(129, 203, 228),
        new(129, 154, 228),
        new(154, 129, 228),
        new(203, 129, 228),
        new(228, 129, 203),
        new(228, 129, 154),
    ];

    /// <summary>The words of the modes, as the menus and the tool's choice list show them.</summary>
    public static IReadOnlyList<(RollNoteColourMode Mode, string Name)> Choices { get; } =
    [
        (RollNoteColourMode.Velocity, "Velocity"),
        (RollNoteColourMode.Pitch, "Pitch"),
        (RollNoteColourMode.String, "String"),
        (RollNoteColourMode.Controller, "Controller (pitch bend)"),
    ];

    /// <summary>The mode the tool and the settings start with (FR-K24).</summary>
    public static RollNoteColourMode Default => RollNoteColourMode.Velocity;

    /// <summary>The words of a mode.</summary>
    public static string NameOf(RollNoteColourMode mode) => Choices.First(choice => choice.Mode == mode).Name;

    /// <summary>The mode with these words; the default one when no mode has them (an old or edited settings file).</summary>
    public static RollNoteColourMode Named(string? name) =>
        Choices.Where(choice => choice.Name == name).Select(choice => choice.Mode).DefaultIfEmpty(Default).First();

    /// <summary>
    /// The colour a mode gives the note at full strength, or null when the mode leaves the note's colour to the painter (the velocity mode, and a string
    /// colouring of a note that has no string).
    /// </summary>
    public static SKColor? Of(RollNoteColourMode mode, RollNote note, RollColours colours) => mode switch
    {
        RollNoteColourMode.Pitch => PitchColour(note.Pitch, colours),
        RollNoteColourMode.String => note.StringNumber is { } stringNumber ? RollTrackColours.Of(stringNumber - 1, colours) : null,
        RollNoteColourMode.Controller => ControllerColour(note, colours),
        _ => null,
    };

    /// <summary>The colour of a note name: the same in every octave.</summary>
    public static SKColor PitchColour(int pitch, RollColours colours)
    {
        var palette = IsDark(colours.Sheet) ? PitchOnDarkSheet : PitchOnLightSheet;
        return palette[((pitch % NotesInOctave) + NotesInOctave) % NotesInOctave];
    }

    /// <summary>How far a note bends, from 0 (straight) to 1 (the bend of <see cref="FullControllerSemitones"/> semitones or more), up or down.</summary>
    public static double ControllerShare(RollNote note)
    {
        if (note.Curve is not { Points.Count: > 0 } curve)
        {
            return 0;
        }

        double furthestWheel = curve.Points.Max(point => Math.Abs(point.Value));
        return Math.Clamp(furthestWheel / (FullControllerSemitones * RollCurves.SemitoneWheel), 0, 1);
    }

    private static SKColor ControllerColour(RollNote note, RollColours colours) =>
        RollDrawing.Mix(colours.Note, colours.Marker, (float)ControllerShare(note));

    private static bool IsDark(SKColor sheet) => (sheet.Red + sheet.Green + sheet.Blue) / 3 < LightestDarkSheet;
}
