using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which notes a random pattern may use between its lowest and highest pitch.</summary>
public enum PitchSource
{
    /// <summary>Only the notes of the chosen scale.</summary>
    Scale,

    /// <summary>Only the tones of the bar's chord (a bar without a chord uses the scale).</summary>
    ChordTones,

    /// <summary>Every semitone.</summary>
    AnyNote,
}

/// <summary>
/// The pitch part of the Random pattern tool: the pitches a bar may use (<see cref="Candidates"/>) and a random one of them for each note of a rhythm. The
/// pitches have a random stream of their own (made from the seed), so changing the pitch settings keeps the rhythm of the same seed.
/// </summary>
public static class RandomPitches
{
    private const int PitchSeedShift = 7919;

    /// <summary>The pitches from lowest to highest, lowest first, that fit the source and that the track can play (<paramref name="isPlayable"/>).</summary>
    public static List<int> Candidates(int lowest, int highest, PitchSource source, ScaleChoice scale, ChordSpec? chord, Func<int, bool> isPlayable)
    {
        var chordClasses = source == PitchSource.ChordTones && chord is not null ? ChordTones.PitchClasses(chord) : null;
        bool Fits(int pitch) => source switch
        {
            PitchSource.AnyNote => true,
            PitchSource.ChordTones when chordClasses is not null => chordClasses.Contains(KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave)),
            _ => scale.Scale.Contains(scale.Root, pitch),
        };

        return [.. Enumerable.Range(lowest, Math.Max(0, highest - lowest + 1)).Where(pitch => Fits(pitch) && isPlayable(pitch))];
    }

    /// <summary>
    /// One note for each rhythm note, with a random pitch from <paramref name="candidatesOfBar"/> (by bar index). Null with the sentence that says why when a
    /// bar that has notes has no pitch to choose from.
    /// </summary>
    public static List<PatternStep>? Assign(IReadOnlyList<RhythmNote> rhythm, IReadOnlyList<int> barTicks, Func<int, IReadOnlyList<int>> candidatesOfBar, int seed, out string problem, int firstBar = 0) =>
        Assign(rhythm, barTicks, (bar, _) => candidatesOfBar(bar), seed, out problem, firstBar);

    /// <summary>The same with pitches that can differ inside a bar: <paramref name="candidatesAt"/> is asked with the bar index and the tick of the note in the pattern.</summary>
    public static List<PatternStep>? Assign(
        IReadOnlyList<RhythmNote> rhythm, IReadOnlyList<int> barTicks, Func<int, int, IReadOnlyList<int>> candidatesAt, int seed, out string problem, int firstBar = 0)
    {
        var random = new Random(seed + PitchSeedShift);
        var steps = new List<PatternStep>();
        foreach (var note in rhythm)
        {
            int bar = BarOf(barTicks, note.Start);
            var candidates = candidatesAt(bar, note.Start);
            if (candidates.Count == 0)
            {
                problem = $"No note between the lowest and the highest pitch fits bar {firstBar + bar + 1}: widen the range or change the notes allowed.";
                return null;
            }

            steps.Add(new PatternStep(note.Start, note.Length, [candidates[random.Next(candidates.Count)]]));
        }

        problem = "";
        return steps;
    }

    private static int BarOf(IReadOnlyList<int> barTicks, int tick)
    {
        int end = 0;
        for (int bar = 0; bar < barTicks.Count; bar++)
        {
            end += barTicks[bar];
            if (tick < end)
            {
                return bar;
            }
        }

        return barTicks.Count - 1;
    }
}
