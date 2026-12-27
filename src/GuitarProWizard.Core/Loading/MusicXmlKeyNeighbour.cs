using System.Globalization;
using System.Xml.Linq;
using static GuitarProWizard.Core.Loading.MusicXmlFile;

namespace GuitarProWizard.Core.Loading;

/// <summary>The note a trill, a turn or a mordent goes to: the next note name above or below, as the written key or the sign at the mark has it.</summary>
internal static class MusicXmlKeyNeighbour
{
    private const string Letters = "CDEFGAB";
    private const string SharpOrder = "FCGDAEB";
    private const string FlatOrder = "BEADGCF";
    private const int SemitonesPerOctave = 12;
    private static readonly int[] LetterSemitones = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>
    /// The semitones from the written note to its neighbour (below 0 downwards). <paramref name="pitch"/> is the pitch element of the file, fifths the written
    /// key of its staff, and accidentalMark the sign at the mark, "" for none.
    /// </summary>
    public static int SemitonesTo(XElement pitch, int fifths, bool isAbove, string accidentalMark)
    {
        int letter = Math.Max(0, Letters.IndexOf(Child(pitch, "step")?.Value.Trim() ?? "C", StringComparison.Ordinal));
        int alter = (int)Value(pitch, "alter");
        int next = (letter + (isAbove ? 1 : Letters.Length - 1)) % Letters.Length;
        int octave = 0;
        if (isAbove && next == 0)
        {
            octave = SemitonesPerOctave;
        }
        else if (!isAbove && next == Letters.Length - 1)
        {
            octave = -SemitonesPerOctave;
        }

        int nextAlter = AlterOf(accidentalMark) ?? AlterInKey(Letters[next], fifths);
        return LetterSemitones[next] + octave + nextAlter - (LetterSemitones[letter] + alter);
    }

    private static int? AlterOf(string accidentalMark) => accidentalMark.Trim().ToLower(CultureInfo.InvariantCulture) switch
    {
        "sharp" => 1,
        "flat" => -1,
        "natural" => 0,
        "double-sharp" or "sharp-sharp" => 2,
        "flat-flat" => -2,
        _ => null,
    };

    private static int AlterInKey(char letter, int fifths)
    {
        if (SharpOrder.IndexOf(letter) < fifths)
        {
            return 1;
        }

        return FlatOrder.IndexOf(letter) < -fifths ? -1 : 0;
    }
}
