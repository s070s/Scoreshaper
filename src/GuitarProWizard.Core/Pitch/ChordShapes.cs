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

    private sealed class Search(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass)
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

            int highestFretted = played.Max();
            int silentStrings = openPitches.Count - played.Count;
            int cost = ((highestFretted + silentStrings) * StepWeight) + played.Sum();
            if (cost >= bestCost)
            {
                return;
            }

            bestCost = cost;
            Best = Enumerable.Range(0, openPitches.Count).Select(index => index >= start && index <= last ? frets[index] : NotPlayed).ToArray();
        }
    }
}
