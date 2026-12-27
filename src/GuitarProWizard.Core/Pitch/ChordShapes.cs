using System.Collections.Concurrent;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Finds a guitar shape for a chord on a tuning: the frets of a run of neighbouring strings that together hold every wanted pitch class.
/// Where every string is higher than the one before (guitar, bass), the lowest string played has the bass pitch class and nothing sounds
/// below it. Elsewhere (ukulele, banjo) a chord on its root may have any tone lowest and prefers to play every string, and an inversion
/// or a slash bass sounds its tone lowest. The fretted notes (open strings are free) stay within a hand span of
/// <see cref="MostHandSpan"/> frets and need at most four fingers; a chord that has no such shape takes one that needs more. Of the shapes
/// that do, the one with the smallest sum of its highest fret and its silent strings wins (a low hand position and a full sound weigh the
/// same), then the one with the lowest frets.
/// </summary>
public static class ChordShapes
{
    /// <summary>The most frets between the lowest and the highest fretted note.</summary>
    public const int MostHandSpan = 4;

    // The fingers that press strings; the thumb is not counted.
    private const int MostFingers = 4;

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

        var search = new Search(openPitches, highestFret, pitchClasses, bassClass, standsOnItsRoot, lowestPitch: lowestPitch, accepts: accepts);
        search.RunFromEveryString();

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
    public static IReadOnlyList<int[]> FindAll(IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot = false) =>
        FindEasiest(openPitches, highestFret, pitchClasses, bassClass, standsOnItsRoot, int.MaxValue).Shapes;

    /// <summary>The first <paramref name="wanted"/> shapes of <see cref="FindAll"/> and the number of all of them, without keeping the others.</summary>
    internal static EasiestShapes FindEasiest(
        IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot, int wanted)
    {
        var easiest = new EasiestShapes(wanted);
        var needingMoreFingers = new EasiestShapes(wanted);
        var search = new Search(openPitches, highestFret, pitchClasses, bassClass, standsOnItsRoot, easiest, needingMoreFingers);
        search.RunFromEveryString();
        return easiest.Total > 0 ? easiest : needingMoreFingers;
    }

    /// <summary>
    /// The fingers a shape needs. One finger holds several strings at one fret when every string between them is not played or is pressed at
    /// that fret or higher; an open string or a lower fret between them needs a new finger.
    /// </summary>
    private static int FingersOf(int[] shape)
    {
        int fingers = 0;
        for (int index = 0; index < shape.Length; index++)
        {
            if (shape[index] > 0 && !IsHeldByAnEarlierFinger(shape, index))
            {
                fingers++;
            }
        }

        return fingers;
    }

    private static bool IsHeldByAnEarlierFinger(int[] shape, int index)
    {
        for (int earlier = index - 1; earlier >= 0; earlier--)
        {
            if (shape[earlier] == shape[index])
            {
                return true;
            }

            if (shape[earlier] != NotPlayed && shape[earlier] < shape[index])
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>How many frets lie between the lowest and the highest fretted note of a shape (open and silent strings are free); 0 for a shape with one fretted note or none.</summary>
    public static int Span(IReadOnlyList<int> shape)
    {
        var fretted = shape.Where(fret => fret > 0).ToList();
        return fretted.Count == 0 ? 0 : fretted.Max() - fretted.Min();
    }

    /// <summary>The lowest fretted fret of a shape; 0 for a shape with open strings only.</summary>
    public static int LowestFret(IReadOnlyList<int> shape) => shape.Where(fret => fret > 0).DefaultIfEmpty(0).Min();

    /// <summary>The easiest shapes of those offered, never more than <paramref name="most"/> at a time, and how many were offered.</summary>
    internal sealed class EasiestShapes(int most)
    {
        private readonly SortedSet<Ranked> kept = new(Comparer<Ranked>.Create(Compare));

        public int Total { get; private set; }

        /// <summary>The most shapes that were ever kept at once.</summary>
        public int MostHeld { get; private set; }

        public IReadOnlyList<int[]> Shapes => [.. kept.Select(ranked => ranked.Frets)];

        /// <param name="frets">The shape as the search holds it; it is copied only when it is kept.</param>
        public void Offer(int span, int lowestFret, int silentStrings, int[] frets)
        {
            Total++;
            var offered = new Ranked(span, lowestFret, silentStrings, frets);
            if (kept.Count >= most)
            {
                var hardest = kept.Max;
                if (Compare(offered, hardest) >= 0)
                {
                    return;
                }

                _ = kept.Remove(hardest);
            }

            _ = kept.Add(offered with { Frets = [.. frets] });
            MostHeld = Math.Max(MostHeld, kept.Count);
        }

        private static int Compare(Ranked first, Ranked second)
        {
            int order = (first.Span, first.LowestFret, first.SilentStrings).CompareTo((second.Span, second.LowestFret, second.SilentStrings));
            for (int index = 0; order == 0 && index < first.Frets.Length; index++)
            {
                order = first.Frets[index].CompareTo(second.Frets[index]);
            }

            return order;
        }

        private readonly record struct Ranked(int Span, int LowestFret, int SilentStrings, int[] Frets);
    }

    /// <summary>What the run of strings holds so far, handed down from string to string; <paramref name="Tones"/> has one bit for each pitch class.</summary>
    private readonly record struct Hand(int LowestFretted, int HighestFret, int FretSum, int LowestSounding, int Tones)
    {
        public static readonly Hand Empty = new(int.MaxValue, 0, 0, int.MaxValue, 0);

        public int Span => HighestFret == 0 ? 0 : HighestFret - LowestFretted;

        public int LowestFret => HighestFret == 0 ? 0 : LowestFretted;

        public Hand With(int fret, int pitch) => new(
            fret > 0 ? Math.Min(LowestFretted, fret) : LowestFretted,
            Math.Max(HighestFret, fret),
            FretSum + fret,
            Math.Min(LowestSounding, pitch),
            Tones | BitOf(pitch));
    }

    private static int BitOf(int pitch) => 1 << KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);

    private sealed class Search(
        IReadOnlyList<int> openPitches, int highestFret, IReadOnlyCollection<int> pitchClasses, int bassClass, bool standsOnItsRoot,
        EasiestShapes? all = null, EasiestShapes? allNeedingMoreFingers = null, int? lowestPitch = null, Func<int[], bool>? accepts = null)
    {
        private readonly int[] frets = Enumerable.Repeat(NotPlayed, openPitches.Count).ToArray();
        private readonly bool stringsRise = openPitches.Zip(openPitches.Skip(1)).All(pair => pair.Second >= pair.First);
        private readonly int wantedTones = pitchClasses.Aggregate(0, (tones, pitchClass) => tones | BitOf(pitchClass));
        private int bestCost = int.MaxValue;
        private int bestCostWithMoreFingers = int.MaxValue;
        private int[]? bestShape;
        private int[]? bestShapeWithMoreFingers;

        /// <summary>The best shape of four fingers or fewer; only when there is none, the best of the others.</summary>
        public int[]? Best => bestShape ?? bestShapeWithMoreFingers;

        public void RunFromEveryString()
        {
            for (int start = 0; start < openPitches.Count; start++)
            {
                Run(start, start, Hand.Empty);
            }
        }

        /// <summary>Tries every fret of the string <paramref name="index"/> (the run began at <paramref name="start"/>), then the next string, and counts each run that fits.</summary>
        private void Run(int start, int index, Hand before)
        {
            if (index == openPitches.Count)
            {
                return;
            }

            for (int fret = 0; fret <= highestFret; fret++)
            {
                int pitch = openPitches[index] + fret;
                int pitchClass = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
                bool isWanted = index == start && stringsRise ? pitchClass == bassClass : (wantedTones & BitOf(pitch)) != 0;
                if (!isWanted)
                {
                    continue;
                }

                frets[index] = fret;
                var hand = before.With(fret, pitch);
                if (hand.Span <= MostHandSpan)
                {
                    Consider(start, index, hand);
                    Run(start, index + 1, hand);
                }
            }

            frets[index] = NotPlayed;
        }

        private void Consider(int start, int last, Hand hand)
        {
            bool hasEveryClass = (hand.Tones & wantedTones) == wantedTones;
            bool anyToneMayBeLowest = !stringsRise && standsOnItsRoot;
            bool soundsTheBassLowest = KeyNames.Modulo(hand.LowestSounding, MusicLimits.SemitonesPerOctave) == bassClass;
            if (!hasEveryClass || (!anyToneMayBeLowest && !soundsTheBassLowest))
            {
                return;
            }

            if (lowestPitch is { } wanted && hand.LowestSounding != wanted)
            {
                return;
            }

            // Every string outside the run is not played here, so the frets are the shape.
            if (accepts is not null && !accepts([.. frets]))
            {
                return;
            }

            int silentStrings = openPitches.Count - (last - start + 1);
            bool needsMoreFingers = FingersOf(frets) > MostFingers;
            if (all is not null)
            {
                var list = needsMoreFingers ? allNeedingMoreFingers! : all;
                list.Offer(hand.Span, hand.LowestFret, silentStrings, frets);
                return;
            }

            int silentCost = silentStrings * (anyToneMayBeLowest ? EveryStringWeight : StepWeight);
            int cost = (hand.HighestFret * StepWeight) + silentCost + hand.FretSum;
            if (needsMoreFingers)
            {
                KeepIfCheaper(cost, ref bestCostWithMoreFingers, ref bestShapeWithMoreFingers);
                return;
            }

            KeepIfCheaper(cost, ref bestCost, ref bestShape);
        }

        private void KeepIfCheaper(int cost, ref int cheapest, ref int[]? shape)
        {
            if (cost >= cheapest)
            {
                return;
            }

            cheapest = cost;
            shape = [.. frets];
        }
    }
}
