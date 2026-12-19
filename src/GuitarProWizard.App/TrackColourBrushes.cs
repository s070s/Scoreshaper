using System.Windows.Media;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App;

/// <summary>The brush of a track colour (0 to 7, <see cref="RollTrackColours"/>) on the sheet now in force, so the strip and the overview show the colour the roll's notes have.</summary>
internal static class TrackColourBrushes
{
    /// <summary>The frozen brush of the colour, or null when the track has none.</summary>
    public static Brush? Of(int? colour)
    {
        if (colour is not { } number)
        {
            return null;
        }

        var skia = RollTrackColours.Of(number, PianoRollColours.Current());
        var brush = new SolidColorBrush(Color.FromRgb(skia.Red, skia.Green, skia.Blue));
        brush.Freeze();
        return brush;
    }
}
