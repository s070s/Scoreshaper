using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>One note of a generated rhythm: where it starts from the first bar (ticks, a quarter note is 960) and how long it sounds.</summary>
public readonly record struct RhythmNote(int Start, int Length);

/// <summary>
/// The rhythm part of the Random pattern tool: over the given bars, each step of a grid (quarter to thirty-second) starts a note with the chance
/// "density" (0 = never, 100 = every step), and a note lasts 1 to "longest" steps. A note never crosses a bar line, so the bars fill exactly, and a
/// length that has no single written value is shortened to one that has. The same seed on the same settings always gives the same rhythm.
/// </summary>
public static class RandomRhythm
{
    /// <summary>The grids the tool offers, with the length of one step in ticks.</summary>
    internal static readonly (string Words, int Ticks)[] Grids = [("Quarter", 960), ("Eighth", 480), ("Sixteenth", 240), ("Thirty-second", 120)];

    /// <summary>The fixed keys of <see cref="Grids"/> that a settings file keeps instead of the shown words.</summary>
    internal static readonly string[] GridKeys = ["quarter", "eighth", "sixteenth", "thirty-second"];

    private const int PercentBase = 100;

    /// <summary>The notes over the bars (<paramref name="barTicks"/> = the length of each bar), in time order; rests are the time between them.</summary>
    public static List<RhythmNote> Build(IReadOnlyList<int> barTicks, int stepTicks, int density, int longestSteps, int seed)
    {
        var random = new Random(seed);
        var notes = new List<RhythmNote>();
        int barStart = 0;
        foreach (int ticks in barTicks)
        {
            int position = 0;
            while (position < ticks)
            {
                int remaining = ticks - position;
                if (!StartsNote(random, density))
                {
                    position += Math.Min(stepTicks, remaining);
                    continue;
                }

                int length = Math.Min(WrittenSteps(random, remaining, stepTicks, longestSteps) * stepTicks, remaining);
                notes.Add(new RhythmNote(barStart + position, length));
                position += length;
            }

            barStart += ticks;
        }

        return notes;
    }

    private static bool StartsNote(Random random, int density) => density >= PercentBase || (density > 0 && random.Next(PercentBase) < density);

    /// <summary>A number of steps from 1 to the longest, lowered until the length is one written note.</summary>
    private static int WrittenSteps(Random random, int remaining, int stepTicks, int longestSteps)
    {
        int steps = longestSteps > 1 ? 1 + random.Next(longestSteps) : 1;
        while (steps > 1 && (steps * stepTicks > remaining || BeatChunker.RestPieces(steps * stepTicks).Count != 1))
        {
            steps--;
        }

        return steps;
    }
}
