using System.Collections.Concurrent;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Finds a guitar shape for a chord on a tuning: the frets of a run of neighbouring strings that together hold every wanted pitch class.
/// Where every string is higher than the one before (guitar, bass), the lowest string played has the bass pitch class and nothing sounds
/// below it. Elsewhere (ukulele, banjo) a chord on its root may have any tone lowest and prefers to play every string, and an inversion
/// or a slash bass sounds its tone lowest. The fretted notes (open strings are free) stay within a hand span of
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
    // More than any hand position, so a shape that plays every string always wins where that is preferred.
    private const int EveryStringWeight = 100 * StepWeight;

    private static readonly ConcurrentDictionary<string, int[]?> FoundByLowestPitch = new();

    /// <summary>
    /// The fret of each string (lowest string first; -1 = not played), or null when no shape exists.
    /// </summary>
    /// <param name="openPitches">The sounding pitch of each open string, lowest string first (capo and transposition already in).</param>
    /// <param name="highestFret">The highest fret that may be used.</param>
    /// <param name="pitchClasses">Every pitch class (0-11) the chord needs; each must sound once or more.</param>
    /// <param name="bassClass">The pitch class of the bass.</param>
    /// <param name="standsOnItsRoot">True for a chord with no inversion and no slash bass.</param>
    /// <param name="lowestPitch">When given, only shapes whose lowest sounding note is exactly this pitch count.</param>
    /// <param name="accepts">When given, only the shapes it takes count. The answer is kept, so it must depend on the other arguments only.</param>
    public static int[]? Find(
        IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot = false,
        int? lowestPitch = null, Func<int[], bool>? accepts = null)
    {
        // The stamp's outline asks at each mouse move, so the shapes of an exact lowest note are searched once.
        string? key = lowestPitch is null ? null
            : $"{string.Join(',', openPitches)}|{highestFret}|{string.Join(',', pitchClasses)}|{bassClass}|{standsOnItsRoot}|{lowestPitch}|{accepts is not null}";
        if (key is not null && FoundByLowestPitch.TryGetValue(key, out var found))
        {
            return found?.ToArray();
        }

        var search = new Search(openPitches, highestFret, pitchClasses, bassClass, standsOnItsRoot, null, lowestPitch, accepts);
        for (int start = 0; start < openPitches.Count; start++)
        {
            search.Run(start, start);
        }

        if (key is not null)
        {
            FoundByLowestPitch[key] = search.Best?.ToArray();
        }

        return search.Best;
    }

    /// <summary>
    /// Every shape <see cref="Find"/> would accept (a run of neighbouring strings, the bass rule of the tuning, every pitch class sounding, the fretted notes within the hand span),
    /// each as the fret of every string (lowest string first; -1 = not played). The easiest first: the smallest span, then the lowest fretted fret, then the shape that plays more
    /// strings, then the lower frets.
    /// </summary>
    public static IReadOnlyList<int[]> FindAll(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot = false)
    {
        var shapes = new List<int[]>();
        var search = new Search(openPitches, highestFret, pitchClasses, bassClass, standsOnItsRoot, shapes);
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

    private sealed class Search(
        IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot, List<int[]>? all = null,
        int? lowestPitch = null, Func<int[], bool>? accepts = null)
    {
        private readonly int[] frets = Enumerable.Repeat(NotPlayed, openPitches.Count).ToArray();
        private readonly bool stringsRise = openPitches.Zip(openPitches.Skip(1)).All(pair => pair.Second >= pair.First);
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
                bool isWanted = index == start && stringsRise ? pitchClass == bassClass : pitchClasses.Contains(pitchClass);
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
            bool anyToneMayBeLowest = !stringsRise && standsOnItsRoot;
            if (!hasEveryClass || (!anyToneMayBeLowest && !SoundsTheBassLowest(start, last)))
            {
                return;
            }

            if (lowestPitch is { } wanted && LowestSounding(start, last) != wanted)
            {
                return;
            }

            if (accepts is not null && !accepts(ShapeOf(start, last)))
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
            int silentCost = silentStrings * (anyToneMayBeLowest ? EveryStringWeight : StepWeight);
            int cost = (highestFretted * StepWeight) + silentCost + played.Sum();
            if (cost >= bestCost)
            {
                return;
            }

            bestCost = cost;
            Best = ShapeOf(start, last);
        }

        private bool SoundsTheBassLowest(int start, int last) =>
            KeyNames.Modulo(LowestSounding(start, last), MusicLimits.SemitonesPerOctave) == bassClass;

        private int LowestSounding(int start, int last) =>
            Enumerable.Range(start, last - start + 1).Min(index => openPitches[index] + frets[index]);

        private int[] ShapeOf(int start, int last) =>
            Enumerable.Range(0, openPitches.Count).Select(index => index >= start && index <= last ? frets[index] : NotPlayed).ToArray();
    }
}
