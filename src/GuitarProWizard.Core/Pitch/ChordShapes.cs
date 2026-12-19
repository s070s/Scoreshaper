using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Finds a guitar shape for a chord on a tuning: the frets of a run of neighbouring strings that together hold every wanted pitch class,
/// with the bass pitch class on the lowest string played. The fretted notes (open strings are free) stay within a hand span of
/// <see cref="MostHandSpan"/> frets. Of the shapes that do, the one with the smallest sum of its highest fret and its silent strings wins
/// (a low hand position and a full sound weigh the same), then the one with the lowest frets.
/// </summary>
public static class ChordShapes
{
    /// <summary>The most frets between the lowest and the highest fretted note.</summary>
    public const int MostHandSpan = 4;

    private const int NotPlayed = -1;
    // One step of the highest fret or one silent string costs this; the sum of the frets (at most 6 x 24) only breaks ties.
    private const int StepWeight = 1000;

    /// <summary>
    /// The fret of each string (lowest string first; -1 = not played), or null when no shape exists.
    /// </summary>
    /// <param name="openPitches">The sounding pitch of each open string, lowest string first (capo and transposition already in).</param>
    /// <param name="highestFret">The highest fret that may be used.</param>
    /// <param name="pitchClasses">Every pitch class (0-11) the chord needs; each must sound once or more.</param>
    /// <param name="bassClass">The pitch class of the lowest string played.</param>
    public static int[]? Find(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass)
    {
        var search = new Search(openPitches, highestFret, pitchClasses, bassClass);
        for (int start = 0; start < openPitches.Count; start++)
        {
            search.Run(start, start);
        }

        return search.Best;
    }

    /// <summary>
    /// Every shape <see cref="Find"/> would accept (a run of neighbouring strings, the bass class lowest, every pitch class sounding, the fretted notes within the hand span),
    /// each as the fret of every string (lowest string first; -1 = not played). The easiest first: the smallest span, then the lowest fretted fret, then the shape that plays more
    /// strings, then the lower frets.
    /// </summary>
    public static IReadOnlyList<int[]> FindAll(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass)
    {
        var shapes = new List<int[]>();
        var search = new Search(openPitches, highestFret, pitchClasses, bassClass, shapes);
        for (int start = 0; start < openPitches.Count; start++)
        {
            search.Run(start, start);
        }

        return [.. shapes
            .OrderBy(Span)
            .ThenBy(LowestFret)
            .ThenByDescending(shape => shape.Count(fret => fret != NotPlayed))
            .ThenBy(shape => string.Join(',', shape.Select(fret => fret.ToString("D2", System.Globalization.CultureInfo.InvariantCulture))), StringComparer.Ordinal)];
    }

    /// <summary>How many frets lie between the lowest and the highest fretted note of a shape (open and silent strings are free); 0 for a shape with one fretted note or none.</summary>
    public static int Span(IReadOnlyList<int> shape)
    {
        var fretted = shape.Where(fret => fret > 0).ToList();
        return fretted.Count == 0 ? 0 : fretted.Max() - fretted.Min();
    }

    /// <summary>The lowest fretted fret of a shape; 0 for a shape with open strings only.</summary>
    public static int LowestFret(IReadOnlyList<int> shape) => shape.Where(fret => fret > 0).DefaultIfEmpty(0).Min();

    private sealed class Search(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, List<int[]>? all = null)
    {
        private readonly int[] frets = Enumerable.Repeat(NotPlayed, openPitches.Count).ToArray();
        private int bestCost = int.MaxValue;

        public int[]? Best { get; private set; }

        /// <summary>Tries every fret of the string <paramref name="index"/> (the run began at <paramref name="start"/>), then the next string, and counts each run that fits.</summary>
        public void Run(int start, int index)
        {
            if (index == openPitches.Count)
            {
                return;
            }

            for (int fret = 0; fret <= highestFret; fret++)
            {
                int pitchClass = KeyNames.Modulo(openPitches[index] + fret, MusicLimits.SemitonesPerOctave);
                bool isWanted = index == start ? pitchClass == bassClass : pitchClasses.Contains(pitchClass);
                if (!isWanted)
                {
                    continue;
                }

                frets[index] = fret;
                if (FitsTheHand(start, index))
                {
                    Consider(start, index);
                    Run(start, index + 1);
                }
            }

            frets[index] = NotPlayed;
        }

        private bool FitsTheHand(int start, int last)
        {
            var fretted = frets.Skip(start).Take(last - start + 1).Where(fret => fret > 0).ToList();
            return fretted.Count == 0 || fretted.Max() - fretted.Min() <= MostHandSpan;
        }

        private void Consider(int start, int last)
        {
            var played = frets.Skip(start).Take(last - start + 1).ToList();
            bool hasEveryClass = pitchClasses.All(wanted => Enumerable.Range(start, last - start + 1).Any(index => KeyNames.Modulo(openPitches[index] + frets[index], MusicLimits.SemitonesPerOctave) == wanted));
            if (!hasEveryClass)
            {
                return;
            }

            if (all is not null)
            {
                all.Add(ShapeOf(start, last));
                return;
            }

            int highestFretted = played.Max();
            int silentStrings = openPitches.Count - played.Count;
            int cost = ((highestFretted + silentStrings) * StepWeight) + played.Sum();
            if (cost >= bestCost)
            {
                return;
            }

            bestCost = cost;
            Best = ShapeOf(start, last);
        }

        private int[] ShapeOf(int start, int last) =>
            Enumerable.Range(0, openPitches.Count).Select(index => index >= start && index <= last ? frets[index] : NotPlayed).ToArray();
    }
}
