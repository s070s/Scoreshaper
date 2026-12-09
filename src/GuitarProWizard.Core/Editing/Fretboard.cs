using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>A place on the fretboard: the string (alphaTab's number, 1 = lowest) and the fret (0 = open string).</summary>
public readonly record struct FretSpot(int StringNumber, int Fret);

/// <summary>
/// The fretboard of a stringed track: its strings and frets on the track's tuning and capo, which fret on which string sounds which
/// pitch, and where a spot is drawn. The grid has one column per fret (column 0 is the open string) and one row per string, the highest
/// string at the top as the tab shows it, so a click's point and a spot's place come from this class and the control only draws.
/// </summary>
public sealed class Fretboard
{
    private readonly Staff staff;

    private Fretboard(Staff staff)
    {
        this.staff = staff;
        StringCount = staff.Tuning.Count;
        HighestFret = BarRules.HighestFret(staff);
    }

    public int StringCount { get; }

    public int HighestFret { get; }

    /// <summary>The columns of the grid: the open string and every fret.</summary>
    public int ColumnCount => HighestFret + 1;

    /// <summary>The fretboard of the staff, or null when the staff has no strings (a drum track or a keyboard track).</summary>
    public static Fretboard? Of(Staff staff) => staff.IsStringed && staff.Tuning.Count > 0 ? new Fretboard(staff) : null;

    /// <summary>The sounding pitch (MIDI number) of a fret on a string.</summary>
    public int PitchAt(FretSpot spot) => StaffPitch.OpenPitch(staff, spot.StringNumber) + spot.Fret - (int)staff.TranspositionPitch;

    /// <summary>Every spot that sounds the pitch, lowest string first.</summary>
    public IReadOnlyList<FretSpot> SpotsFor(int pitch)
    {
        var spots = new List<FretSpot>();
        for (int stringNumber = 1; stringNumber <= StringCount; stringNumber++)
        {
            int fret = StaffPitch.FretFor(staff, stringNumber, pitch);
            if (fret >= 0 && fret <= HighestFret)
            {
                spots.Add(new FretSpot(stringNumber, fret));
            }
        }

        return spots;
    }

    /// <summary>The note name of the open string ("E", "A#"), for the label at the left of its row.</summary>
    public string StringName(int stringNumber) =>
        KeyNames.PitchClassName(KeyNames.Modulo(PitchAt(new FretSpot(stringNumber, 0)), KeyNames.KeyCount), false);

    /// <summary>The spot under a point of a drawing <paramref name="width"/> by <paramref name="height"/>, or null outside it.</summary>
    public FretSpot? SpotAt(double x, double y, double width, double height)
    {
        if (x < 0 || y < 0 || x >= width || y >= height || width <= 0 || height <= 0)
        {
            return null;
        }

        int column = (int)(x / (width / ColumnCount));
        int row = (int)(y / (height / StringCount));
        return new FretSpot(StringCount - row, column);
    }

    /// <summary>The middle of a spot's cell in a drawing <paramref name="width"/> by <paramref name="height"/>.</summary>
    public (double X, double Y) CentreOf(FretSpot spot, double width, double height)
    {
        double cellWidth = width / ColumnCount;
        double cellHeight = height / StringCount;
        return ((spot.Fret + 0.5) * cellWidth, (StringCount - spot.StringNumber + 0.5) * cellHeight);
    }
}
