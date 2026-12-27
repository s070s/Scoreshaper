using AlphaTab.Model;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The colour of a track's notes where they are drawn faintly behind another track's (FR-A30, BR-GF33). Each track index has its own colour from a fixed
/// palette, so a track keeps its colour while the others come and go (a song with more tracks than colours repeats them). The palette has one set for a light
/// sheet and one for a dark one; none of the colours is the notes' blue, the selection's orange or the out-of-range red, and every colour stays clearly apart
/// from its sheet, also the plain white and black sheets of high contrast.
/// </summary>
public static class RollTrackColours
{
    private const int LightestDarkSheet = 128;

    private static readonly SKColor[] OnLightSheet =
    [
        new(30, 140, 60),
        new(130, 60, 170),
        new(0, 135, 145),
        new(190, 40, 130),
        new(120, 120, 0),
        new(140, 80, 30),
        new(90, 100, 130),
        new(70, 130, 0),
    ];

    private static readonly SKColor[] OnDarkSheet =
    [
        new(110, 210, 120),
        new(190, 140, 240),
        new(70, 210, 220),
        new(240, 110, 190),
        new(210, 210, 90),
        new(210, 160, 110),
        new(150, 165, 200),
        new(170, 235, 80),
    ];

    /// <summary>How many different colours there are before they repeat.</summary>
    public static int Count => OnLightSheet.Length;

    /// <summary>The colour of the track's notes on the roll's sheet (full strength: the painter makes it faint).</summary>
    public static SKColor Of(int trackIndex, RollColours colours)
    {
        var palette = IsDark(colours.Sheet) ? OnDarkSheet : OnLightSheet;
        return palette[Math.Abs(trackIndex % palette.Length)];
    }

    /// <summary>The colour of a track in the roll: the one the person gave it (<paramref name="chosen"/>, see <see cref="ChosenIn"/>), else the automatic one by its place.</summary>
    public static SKColor Of(int trackIndex, IReadOnlyList<int?>? chosen, RollColours colours)
    {
        int? given = chosen is not null && trackIndex >= 0 && trackIndex < chosen.Count ? chosen[trackIndex] : null;
        return Of(given ?? trackIndex, colours);
    }

    /// <summary>The colour number each track of the song was given (<see cref="TrackColours"/>), in song order; null for a track without one.</summary>
    public static int?[] ChosenIn(Score score) => [.. score.Tracks.Select(TrackColours.Of)];

    private static bool IsDark(SKColor sheet) => (sheet.Red + sheet.Green + sheet.Blue) / 3 < LightestDarkSheet;
}
