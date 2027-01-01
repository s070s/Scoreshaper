using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Midi;

/// <summary>Open-string pitches of a tab track, highest string (string 1) first. No strings = notes written as pitches.</summary>
public sealed record Tuning(int[] OpenStrings)
{
    public bool IsFretted => OpenStrings.Length > 0;
}

/// <summary>A note's place on the neck: string 1 = highest string.</summary>
public sealed record FretPlace(int String, int Fret);

/// <summary>
/// The notes that start at one moment, for <see cref="TabPlanner.PlaceVoice"/>: when it starts, the pitches and where each one ends, the
/// strings it may use (<paramref name="Tuning"/>) and the strings of that tuning (1 = its first) that earlier notes are known to hold.
/// <paramref name="NeedsFinger"/> marks the pitches whose note is bent, shaken or slid (same order; null: none).
/// </summary>
public sealed record VoiceMoment(
    int Start, IReadOnlyList<int> Pitches, IReadOnlyList<int> Ends, Tuning Tuning, IReadOnlyList<int> HeldStrings, IReadOnlyList<bool>? NeedsFinger = null);

/// <summary>
/// MIDI files have no tablature, so strings and frets are chosen here: a tuning that fits the track's lowest note, and for
/// each chord the strings that keep the hand near where it already is.
/// </summary>
public static class TabPlanner
{

    private static readonly int[] StandardGuitar = [64, 59, 55, 50, 45, 40];
    private static readonly int[] ExtraGuitarStrings = [35, 30]; // B1 for 7 strings, F#1 for 8 strings
    private static readonly int[] StandardBass = [43, 38, 33, 28];
    private const int ExtraBassString = 23; // B0 for 5 strings
    // Down to here (C2) a guitarist keeps six strings and tunes all of them down; only below it is a seventh string added.
    private const int LowestTunedDownSixStringNote = 36;

    /// <summary>A hand on one place reaches this fret and the three above it without moving.</summary>
    public const int HandReach = 3;

    // The prices of PlaceVoice. They are the real prices times 20, so that they are whole numbers and equal rows are decided the same way each time.
    private const int HighestHandPlace = 20;
    private const int FretOutOfReachPrice = 40; // 2 for each fret the note is away from the reach of the hand
    private const int OpenStringHighHandPrice = 30; // 1.5 for an open string while the hand is up the neck
    private const int HighestHandWithFreeOpenStrings = 4;
    private const int HandHeightPrice = 2; // 0.10 for each fret the hand stands higher
    private const int HandMovePrice = 10; // 0.5 for moving the hand at all
    private const int HandMovePricePerFret = 20;
    // More than any fret, less than leaving a note out: a ringing note is only cut off when there is no other string.
    private const int HeldStringPrice = 2000;
    private const int VoiceLeaveOutCost = 10_000;

    // Leaving a note out costs more than any fret choice, so notes are only left out when they cannot be placed.
    private const int LeaveOutCost = 1000;

    // A chord wider than one hand: each fret more costs more than any way of the hand, but never so much that a note is left out for it.
    private const int StretchPricePerFret = 50;
    private const int HighestStretchPrice = 800;

    // An open string for a note a finger has to hold: more than any fret, less than leaving the note out, so it is the last choice.
    private const int OpenStringFingerPrice = 500;
    private const int VoiceOpenStringFingerPrice = 1500;

    public static Tuning ChooseTuning(InstrumentFamily family, int lowestPitch)
    {
        if (family == InstrumentFamily.Guitars)
        {
            // A low string is added only while the lowest note is still below the current lowest string, and too low for six strings tuned down.
            var strings = StandardGuitar.ToList();
            foreach (int extraString in ExtraGuitarStrings)
            {
                if (lowestPitch >= strings[^1] || lowestPitch >= LowestTunedDownSixStringNote)
                {
                    break;
                }

                strings.Add(extraString);
            }

            return TunedDownToFit([.. strings], lowestPitch);
        }

        if (family == InstrumentFamily.Bass)
        {
            int[] strings = lowestPitch < StandardBass[^1] ? [.. StandardBass, ExtraBassString] : StandardBass;
            return TunedDownToFit(strings, lowestPitch);
        }

        return new Tuning([]);
    }

    /// <summary>Music lower than even the extra strings is played on a down-tuned instrument: every string goes down together.</summary>
    private static Tuning TunedDownToFit(int[] strings, int lowestPitch)
    {
        int stepsDown = Math.Max(0, strings[^1] - lowestPitch);
        return new Tuning(strings.Select(openString => openString - stepsDown).ToArray());
    }

    /// <summary>
    /// Place for each pitch (same order), or null for a pitch that fits on no free string. Higher notes take higher
    /// strings; the cheapest choice keeps frets close to handPosition (open strings are free) and inside the reach of one hand.
    /// <paramref name="needsFinger"/> marks the pitches that should not go to an open string (same order).
    /// </summary>
    public static FretPlace?[] PlaceChord(
        IReadOnlyList<int> pitches, Tuning tuning, int handPosition, int lowestFret = 0, int highestFret = MusicLimits.HighestFret,
        IReadOnlyList<bool>? needsFinger = null)
    {
        int FretCost(int stringIndex, int fret) => fret == 0 ? 0 : Math.Abs(fret - handPosition);
        var prices = new ChordPrices(FretCost, LeaveOutCost, needsFinger?.ToArray(), OpenStringFingerPrice, StretchPricePerFret);
        var places = CheapestPlaces(pitches, tuning.OpenStrings, lowestFret, highestFret, prices).Places;
        if (pitches.Count > tuning.OpenStrings.Length || IsComfortable(places))
        {
            return places;
        }

        // A high open string can sound under lower fretted notes, which the search above (higher note, higher string) never tries.
        return new AnyStringSearch(pitches, tuning.OpenStrings, lowestFret, highestFret, prices).Cheapest() ?? places;
    }

    /// <summary>Every note is placed and the fretted notes are within the stretch of a hand.</summary>
    private static bool IsComfortable(FretPlace?[] places)
    {
        var frets = places.Where(place => place is { Fret: > 0 }).Select(place => place!.Fret).ToList();
        return places.All(place => place is not null) && (frets.Count == 0 || frets.Max() - frets.Min() <= Pitch.ChordSearch.HandStretch);
    }

    /// <summary>
    /// Places for a whole run of moments (a voice, or all voices of a track), chosen together: for each moment and each place of the hand
    /// the cheapest strings, then the cheapest row of hand places, where each move of the hand has a price. The result has the places of
    /// each moment in the order of its pitches. <paramref name="startHand"/> is where the hand is before the first moment, if anywhere.
    /// </summary>
    public static List<FretPlace?[]> PlaceVoice(
        IReadOnlyList<VoiceMoment> moments, int? startHand = null, int lowestFret = 0, int highestFret = MusicLimits.HighestFret)
    {
        if (moments.Count == 0)
        {
            return [];
        }

        // busy[string] of a path is where the note on that string ends.
        int stringCount = moments.Max(moment => moment.Tuning.OpenStrings.Length);
        var start = new HandPath(0, new int[stringCount], [], null);
        var paths = new HandPath[HighestHandPlace];
        for (int index = 0; index < moments.Count; index++)
        {
            var next = new HandPath[HighestHandPlace];
            for (int hand = 1; hand <= HighestHandPlace; hand++)
            {
                next[hand - 1] = index == 0
                    ? Step(moments[index], hand, [(start, startHand ?? hand)], lowestFret, highestFret)
                    : Step(moments[index], hand, paths.Select((path, from) => (path, from + 1)), lowestFret, highestFret);
            }

            paths = next;
        }

        var places = new List<FretPlace?[]>();
        for (var last = paths.MinBy(path => path.Cost)!; last.Before is not null; last = last.Before)
        {
            places.Add(last.Places);
        }

        places.Reverse();
        return places;
    }

    /// <summary>The cheapest way to have the hand on <paramref name="hand"/> at this moment, coming from one of the earlier paths.</summary>
    private static HandPath Step(VoiceMoment moment, int hand, IEnumerable<(HandPath Path, int Hand)> earlier, int lowestFret, int highestFret)
    {
        // Paths that hold the same strings get the same chord, so it is worked out once.
        var chords = new Dictionary<int, (FretPlace?[] Places, int Cost)>();
        HandPath? bestBefore = null;
        FretPlace?[] bestPlaces = [];
        long bestCost = long.MaxValue;
        foreach (var (path, from) in earlier)
        {
            int held = HeldMask(moment, path.BusyUntil);
            if (!chords.TryGetValue(held, out var chord))
            {
                // The reach of the hand is priced note by note here, so the stretch of the chord has no price of its own.
                var prices = new ChordPrices(
                    (stringIndex, fret) => HandFretCost(fret, hand) + ((held & (1 << stringIndex)) != 0 ? HeldStringPrice : 0),
                    VoiceLeaveOutCost, moment.NeedsFinger?.ToArray(), VoiceOpenStringFingerPrice, StretchPricePerFret: 0);
                chord = CheapestPlaces(moment.Pitches, moment.Tuning.OpenStrings, lowestFret, highestFret, prices);
                chords[held] = chord;
            }

            long cost = path.Cost + MovePrice(from, hand) + chord.Cost;
            // On equal prices the hand stays where it is.
            if (cost < bestCost || (cost == bestCost && from == hand))
            {
                (bestBefore, bestPlaces, bestCost) = (path, chord.Places, cost);
            }
        }

        var busyUntil = (int[])bestBefore!.BusyUntil.Clone();
        for (int index = 0; index < bestPlaces.Length; index++)
        {
            if (bestPlaces[index] is { } place)
            {
                busyUntil[place.String - 1] = moment.Ends[index];
            }
        }

        return new HandPath(bestCost + (HandHeightPrice * hand), busyUntil, bestPlaces, bestBefore);
    }

    private static int HeldMask(VoiceMoment moment, int[] busyUntil)
    {
        int held = 0;
        for (int index = 0; index < moment.Tuning.OpenStrings.Length; index++)
        {
            if (busyUntil[index] > moment.Start || moment.HeldStrings.Contains(index + 1))
            {
                held |= 1 << index;
            }
        }

        return held;
    }

    private static int MovePrice(int from, int to) => from == to ? 0 : HandMovePrice + (HandMovePricePerFret * Math.Abs(to - from));

    private static int HandFretCost(int fret, int hand)
    {
        if (fret == 0)
        {
            return hand > HighestHandWithFreeOpenStrings ? OpenStringHighHandPrice : 0;
        }

        int outOfReach = Math.Max(0, Math.Max(hand - fret, fret - (hand + HandReach)));
        return FretOutOfReachPrice * outOfReach;
    }

    /// <summary>The cheapest strings for one chord (places in the order of the pitches) and what they cost.</summary>
    private static (FretPlace?[] Places, int Cost) CheapestPlaces(
        IReadOnlyList<int> pitches, int[] openStrings, int lowestFret, int highestFret, ChordPrices prices)
    {
        var order = Enumerable.Range(0, pitches.Count).OrderByDescending(index => pitches[index]).ToArray();
        var needsFinger = order.Select(index => prices.NeedsFinger?[index] == true).ToArray();
        var search = new ChordSearch(order.Select(index => pitches[index]).ToArray(), openStrings, lowestFret, highestFret, prices with { NeedsFinger = needsFinger });
        int[] strings = search.CheapestStrings();

        var places = new FretPlace?[pitches.Count];
        for (int position = 0; position < order.Length; position++)
        {
            int stringIndex = strings[position];
            if (stringIndex >= 0)
            {
                places[order[position]] = new FretPlace(stringIndex + 1, pitches[order[position]] - openStrings[stringIndex]);
            }
        }

        return (places, search.CheapestRest(0, 0, Frets.None).Cost);
    }

    /// <summary>What the places of one chord cost; <paramref name="NeedsFinger"/> is in the order of the pitches.</summary>
    private sealed record ChordPrices(
        Func<int, int, int> FretCost, int LeaveOutCost, bool[]? NeedsFinger, int OpenStringFingerPrice, int StretchPricePerFret);

    /// <summary>The lowest and the highest fretted fret of the notes placed so far; open strings do not count.</summary>
    private readonly record struct Frets(int Lowest, int Highest)
    {
        public static Frets None => new(int.MaxValue, 0);

        public Frets With(int fret) => fret == 0 ? this : new(Math.Min(Lowest, fret), Math.Max(Highest, fret));
    }

    /// <summary>One row of hand places so far: its price, where the note on each string ends, and the places of its last moment.</summary>
    private sealed record HandPath(long Cost, int[] BusyUntil, FretPlace?[] Places, HandPath? Before);

    /// <summary>Average fretted (not open) position of a chord, used as the hand position for the next chord.</summary>
    public static int HandPositionAfter(IEnumerable<FretPlace?> places, int previous)
    {
        var frets = places.Where(place => place is { Fret: > 0 }).Select(place => place!.Fret).ToList();
        return frets.Count == 0 ? previous : (int)Math.Round(frets.Average());
    }

    /// <summary>
    /// The cheapest places with any free string for each note, every note placed and the fretted ones within the stretch of a hand. A branch ends as
    /// soon as its price or its stretch is over the limit, so it needs no memory.
    /// </summary>
    private sealed class AnyStringSearch(IReadOnlyList<int> pitches, int[] openStrings, int lowestFret, int highestFret, ChordPrices prices)
    {
        private readonly int[] highToLow = Enumerable.Range(0, pitches.Count).OrderByDescending(index => pitches[index]).ToArray();
        private readonly FretPlace?[] current = new FretPlace?[pitches.Count];
        private FretPlace?[]? cheapest;
        private int cheapestCost = int.MaxValue;

        /// <summary>Places in the order of the pitches; null when no such places exist.</summary>
        public FretPlace?[]? Cheapest()
        {
            Place(0, 0, 0, Frets.None);
            return cheapest;
        }

        private void Place(int position, int takenStrings, int cost, Frets placed)
        {
            if (position == highToLow.Length)
            {
                cheapest = (FretPlace?[])current.Clone();
                cheapestCost = cost;
                return;
            }

            int note = highToLow[position];
            for (int stringIndex = 0; stringIndex < openStrings.Length; stringIndex++)
            {
                int fret = pitches[note] - openStrings[stringIndex];
                bool isTaken = (takenStrings & (1 << stringIndex)) != 0;
                if (isTaken || fret < lowestFret || fret > highestFret)
                {
                    continue;
                }

                var withFret = placed.With(fret);
                int openFingerPrice = fret == 0 && prices.NeedsFinger?[note] == true ? prices.OpenStringFingerPrice : 0;
                int newCost = cost + prices.FretCost(stringIndex, fret) + openFingerPrice;
                if (newCost >= cheapestCost || withFret.Highest - withFret.Lowest > Pitch.ChordSearch.HandStretch)
                {
                    continue;
                }

                current[note] = new FretPlace(stringIndex + 1, fret);
                Place(position + 1, takenStrings | (1 << stringIndex), newCost, withFret);
            }
        }
    }

    /// <summary>
    /// Finds the cheapest way to put the notes (high to low) on strings (high to low). What the rest of a chord costs depends only on the
    /// next note and the first free string, so each such pair is worked out once; trying every way takes minutes for a chord of 50 notes.
    /// </summary>
    private sealed class ChordSearch(int[] pitches, int[] openStrings, int lowestFret, int highestFret, ChordPrices prices)
    {
        private readonly Dictionary<(int Note, int FirstFreeString, Frets Placed), (int Cost, int StringIndex)> cheapestRests = [];

        /// <summary>String index per note (high to low), or -1 when the note is left out.</summary>
        public int[] CheapestStrings()
        {
            var strings = new int[pitches.Length];
            int firstFreeString = 0;
            var placed = Frets.None;
            for (int note = 0; note < pitches.Length; note++)
            {
                strings[note] = CheapestRest(note, firstFreeString, placed).StringIndex;
                if (strings[note] >= 0)
                {
                    firstFreeString = strings[note] + 1;
                    placed = Placed(placed, pitches[note] - openStrings[strings[note]]);
                }
            }

            return strings;
        }

        /// <summary>The price of this note and all after it, and the string of this note in the cheapest choice.</summary>
        public (int Cost, int StringIndex) CheapestRest(int note, int firstFreeString, Frets placed)
        {
            if (note == pitches.Length)
            {
                return (StretchPrice(placed), -1);
            }

            if (cheapestRests.TryGetValue((note, firstFreeString, placed), out var known))
            {
                return known;
            }

            // Strings from the highest one, leaving the note out last; of two equal prices the first one stays.
            var cheapest = (Cost: int.MaxValue, StringIndex: -1);
            for (int stringIndex = firstFreeString; stringIndex < openStrings.Length; stringIndex++)
            {
                int fret = pitches[note] - openStrings[stringIndex];
                if (fret < lowestFret || fret > highestFret)
                {
                    continue;
                }

                int openFingerPrice = fret == 0 && prices.NeedsFinger![note] ? prices.OpenStringFingerPrice : 0;
                int cost = prices.FretCost(stringIndex, fret) + openFingerPrice + CheapestRest(note + 1, stringIndex + 1, Placed(placed, fret)).Cost;
                if (cost < cheapest.Cost)
                {
                    cheapest = (cost, stringIndex);
                }
            }

            int leftOutCost = prices.LeaveOutCost + CheapestRest(note + 1, firstFreeString, placed).Cost;
            if (leftOutCost < cheapest.Cost)
            {
                cheapest = (leftOutCost, -1);
            }

            cheapestRests[(note, firstFreeString, placed)] = cheapest;
            return cheapest;
        }

        // Without a price for the stretch the frets are not told apart, so each pair of note and string is still worked out once only.
        private Frets Placed(Frets placed, int fret) => prices.StretchPricePerFret == 0 ? placed : placed.With(fret);

        private int StretchPrice(Frets placed)
        {
            int tooWide = placed.Highest - placed.Lowest - Pitch.ChordSearch.HandStretch;
            return tooWide <= 0 ? 0 : Math.Min(HighestStretchPrice, tooWide * prices.StretchPricePerFret);
        }
    }
}
