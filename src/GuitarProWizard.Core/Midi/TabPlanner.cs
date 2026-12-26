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
/// MIDI files have no tablature, so strings and frets are chosen here: a tuning that fits the track's lowest note, and for
/// each chord the strings that keep the hand near where it already is.
/// </summary>
public static class TabPlanner
{

    private static readonly int[] StandardGuitar = [64, 59, 55, 50, 45, 40];
    private static readonly int[] ExtraGuitarStrings = [35, 30]; // B1 for 7 strings, F#1 for 8 strings
    private static readonly int[] StandardBass = [43, 38, 33, 28];
    private const int ExtraBassString = 23; // B0 for 5 strings

    // Leaving a note out costs more than any fret choice, so notes are only left out when they cannot be placed.
    private const int LeaveOutCost = 1000;

    public static Tuning ChooseTuning(InstrumentFamily family, int lowestPitch)
    {
        if (family == InstrumentFamily.Guitars)
        {
            // A low string is added only while the lowest note is still below the current lowest string.
            var strings = StandardGuitar.ToList();
            foreach (int extraString in ExtraGuitarStrings)
            {
                if (lowestPitch >= strings[^1])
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
    /// strings; the cheapest choice keeps frets close to handPosition (open strings are free).
    /// </summary>
    public static FretPlace?[] PlaceChord(
        IReadOnlyList<int> pitches, Tuning tuning, int handPosition, int lowestFret = 0, int highestFret = MusicLimits.HighestFret)
    {
        var order = Enumerable.Range(0, pitches.Count).OrderByDescending(index => pitches[index]).ToArray();
        var search = new ChordSearch(order.Select(index => pitches[index]).ToArray(), tuning.OpenStrings, handPosition, lowestFret, highestFret);
        search.Run(0, 0, 0);

        var places = new FretPlace?[pitches.Count];
        for (int position = 0; position < order.Length; position++)
        {
            int stringIndex = search.BestStrings[position];
            if (stringIndex >= 0)
            {
                places[order[position]] = new FretPlace(stringIndex + 1, pitches[order[position]] - tuning.OpenStrings[stringIndex]);
            }
        }

        return places;
    }

    /// <summary>Average fretted (not open) position of a chord, used as the hand position for the next chord.</summary>
    public static int HandPositionAfter(IEnumerable<FretPlace?> places, int previous)
    {
        var frets = places.Where(place => place is { Fret: > 0 }).Select(place => place!.Fret).ToList();
        return frets.Count == 0 ? previous : (int)Math.Round(frets.Average());
    }

    /// <summary>Tries every way to put the notes (high to low) on strings (high to low) and keeps the cheapest.</summary>
    private sealed class ChordSearch(int[] pitches, int[] openStrings, int handPosition, int lowestFret, int highestFret)
    {
        private readonly int[] current = new int[pitches.Length];

        public int BestCost { get; private set; } = int.MaxValue;

        /// <summary>String index per note (high to low), or -1 when the note is left out.</summary>
        public int[] BestStrings { get; private set; } = Enumerable.Repeat(-1, pitches.Length).ToArray();

        public void Run(int note, int firstFreeString, int cost)
        {
            if (cost >= BestCost)
            {
                return;
            }

            if (note == pitches.Length)
            {
                BestCost = cost;
                BestStrings = (int[])current.Clone();
                return;
            }

            for (int stringIndex = firstFreeString; stringIndex < openStrings.Length; stringIndex++)
            {
                int fret = pitches[note] - openStrings[stringIndex];
                if (fret < lowestFret || fret > highestFret)
                {
                    continue;
                }

                current[note] = stringIndex;
                Run(note + 1, stringIndex + 1, cost + FretCost(fret));
            }

            current[note] = -1;
            Run(note + 1, firstFreeString, cost + LeaveOutCost);
        }

        private int FretCost(int fret) => fret == 0 ? 0 : Math.Abs(fret - handPosition);
    }
}
