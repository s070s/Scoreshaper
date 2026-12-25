using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>A barre line says on which fret the finger lies, so it moves with the notes under it, or goes when they no longer lie on one fret.</summary>
internal static class BarreLine
{
    private const int NoFret = -1;
    private const int MostBarsNamed = 8;

    /// <summary>Where each sounding note of the beat is now; read before the notes move.</summary>
    public static List<(Note Note, int String, int Fret)> PlacesOf(Beat beat) =>
        beat.Notes.Where(note => note.IsStringed && !note.IsDead).Select(note => (note, (int)note.String, (int)note.Fret)).ToList();

    /// <summary>
    /// Call after the notes moved. The barre line moves by the frets every fretted note moved on its own string; otherwise it is taken off.
    /// <paramref name="stringShift"/> is how far the numbers of all strings moved (strings added or removed at the low end). True when the line was taken off.
    /// </summary>
    public static bool Follow(Beat beat, IReadOnlyList<(Note Note, int String, int Fret)> before, int stringShift = 0)
    {
        bool stayed = before.All(place => place.Note.String == place.String + stringShift && place.Note.Fret == place.Fret);
        if (beat.BarreShape == BarreShape.None || stayed)
        {
            return false;
        }

        var fretted = before.Where(place => place.Fret > 0).ToList();
        var moves = fretted.Select(place => (int)place.Note.Fret - place.Fret).Distinct().ToList();
        bool keptStrings = fretted.All(place => place.Note.String == place.String + stringShift);
        int fret = moves.Count == 1 ? (int)beat.BarreFret + moves[0] : NoFret;
        if (keptStrings && fret is >= 1 and <= MusicLimits.HighestFret)
        {
            beat.BarreFret = fret;
            return false;
        }

        beat.BarreShape = BarreShape.None;
        beat.BarreFret = NoFret;
        return true;
    }

    /// <summary>The sentence about the barre lines taken off in these bars (numbered from 1); "" when none was.</summary>
    public static string Sentence(IEnumerable<int> barNumbers)
    {
        var bars = barNumbers.Distinct().Order().ToList();
        if (bars.Count == 0)
        {
            return "";
        }

        if (bars.Count == 1)
        {
            return $"The barre line in bar {bars[0]} was taken off, because its notes moved to other places.";
        }

        string more = bars.Count > MostBarsNamed ? $" and {bars.Count - MostBarsNamed} more" : "";
        return $"The barre lines in bars {string.Join(", ", bars.Take(MostBarsNamed))}{more} were taken off, because their notes moved to other places.";
    }
}
