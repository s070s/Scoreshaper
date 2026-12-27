using GuitarProWizard.Core.Sheets;
using SheetLength = GuitarProWizard.Core.Sheets.NoteLength;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>Cuts a stretch of one bar into written note values (plain or dotted, a whole down to a 64th) in a sensible metric order.</summary>
internal static class LayoutPieces
{
    // Plain values from the longest to the shortest (MeterGrid knows their written form).
    private static readonly int[] PlainTicks = [MeterGrid.WholeTicks, 1920, 960, 480, 240, 120, 60];

    private static readonly SheetLength[] PlainValues = [.. PlainTicks.Select(ticks => MeterGrid.LengthOf(ticks)!)];

    /// <summary>
    /// The pieces of <paramref name="length"/> ticks that start <paramref name="start"/> ticks into the bar, in order (both multiples of a 64th).
    /// A stretch that is one written value stays one note (a dotted quarter stays a dotted quarter, a syncopated half stays a half); else the
    /// longest plain value that starts where a value of its own length would start comes first, so the bar's beats stay readable.
    /// Uses <see cref="MeterGrid.LengthOf"/> (the written form of a length); RhythmGrid works on MIDI grids (its 64th is only for crowded beats of MIDI files), so it does not fit.
    /// </summary>
    internal static List<SheetLength> Cut(int start, int length)
    {
        var pieces = new List<SheetLength>();
        int position = start;
        int left = length;
        while (left > 0)
        {
            var piece = MeterGrid.LengthOf(left) ?? LongestAligned(position, left);
            pieces.Add(piece);
            position += piece.Ticks;
            left -= piece.Ticks;
        }

        return pieces;
    }

    private static SheetLength LongestAligned(int position, int left) =>
        PlainValues.First(value => value.Ticks <= left && position % value.Ticks == 0);
}
