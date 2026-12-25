namespace GuitarProWizard.Core.Audio;

/// <summary>
/// A stretch with no clear beat (a free intro, a pause, a quiet passage, or one missed beat) leaves a hole in the list of beats,
/// which would squeeze all of it into one beat. The hole is filled with evenly spaced beats at the speed around it.
/// </summary>
public static class BeatHoles
{
    // A space this many times the usual one is a hole; a slow-down of a quarter (1.33 times) stays as played.
    private const double HoleShare = 1.75;

    // The usual space is the middle one of this many spaces on each side, so a second hole or a jittery beat does not move it.
    private const int NeighboursEachSide = 4;

    /// <summary>The beats in rising order with every hole filled; the same beats when there is none.</summary>
    public static double[] Fill(IReadOnlyList<double> beatSeconds)
    {
        var spaces = beatSeconds.Zip(beatSeconds.Skip(1), (first, second) => second - first).ToList();
        var filled = beatSeconds.Take(1).ToList();
        for (int index = 0; index < spaces.Count; index++)
        {
            int parts = PartsOf(spaces, index);
            for (int part = 1; part < parts; part++)
            {
                filled.Add(beatSeconds[index] + (spaces[index] * part / parts));
            }

            filled.Add(beatSeconds[index + 1]);
        }

        return [.. filled];
    }

    /// <summary>
    /// The job with the holes in its found beats filled, and its half and double tempo beats worked out again from them (a hole
    /// changes which beats are even), as the add-on works them out: every other beat, and a beat between each two. The same job
    /// when its beats have no hole.
    /// </summary>
    public static AudioJobResult Fill(AudioJobResult job)
    {
        double[] beats = Fill(job.BeatSeconds);
        if (beats.Length == job.BeatSeconds.Count)
        {
            return job;
        }

        return job with
        {
            BeatSeconds = beats,
            HalfTempo = job.HalfTempo with { BeatSeconds = [.. beats.Where((_, index) => index % 2 == 0)] },
            DoubleTempo = job.DoubleTempo with { BeatSeconds = WithMidpoints(beats) },
        };
    }

    // How many beats long the space is: 1 unless it is a hole.
    private static int PartsOf(List<double> spaces, int index)
    {
        int first = Math.Max(0, index - NeighboursEachSide);
        int last = Math.Min(spaces.Count - 1, index + NeighboursEachSide);
        var around = Enumerable.Range(first, last - first + 1).Where(other => other != index).Select(other => spaces[other]).Order().ToList();
        if (around.Count == 0)
        {
            return 1;
        }

        double usual = around[around.Count / 2];
        return usual > 0 && spaces[index] > usual * HoleShare ? (int)Math.Round(spaces[index] / usual) : 1;
    }

    private static double[] WithMidpoints(double[] beats) =>
        [.. beats.SelectMany((beat, index) => index + 1 < beats.Length ? new[] { beat, (beat + beats[index + 1]) / 2 } : [beat])];
}
