namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Euclidean rhythm: <c>hits</c> hits spread as evenly as possible over <c>steps</c> steps (Bjorklund's way of dividing: the hits and the misses are paired
/// off again and again). 3 hits in 8 steps are x..x..x., 5 in 8 are x.xx.xx., 7 in 16 are x..x.x.x..x.x.x. A rotation moves the whole pattern later (positive)
/// or earlier (negative) round the circle of steps.
/// </summary>
public static class Euclid
{
    /// <summary>
    /// True for a hit, false for a miss, for each step. Fewer than one step gives no steps; hits are kept to 0 up to the steps (no hits = all misses, as many
    /// hits as steps = all hits).
    /// </summary>
    public static bool[] Pattern(int hits, int steps, int rotation)
    {
        if (steps < 1)
        {
            return [];
        }

        int kept = Math.Clamp(hits, 0, steps);
        var pattern = Spread(kept, steps);
        var rotated = new bool[steps];
        for (int step = 0; step < steps; step++)
        {
            rotated[((step + rotation) % steps + steps) % steps] = pattern[step];
        }

        return rotated;
    }

    /// <summary>Pairs the hit groups with the miss groups until at most one group of leftovers remains, then lists the groups in order.</summary>
    private static List<bool> Spread(int hits, int steps)
    {
        var heads = Enumerable.Range(0, hits).Select(_ => new List<bool> { true }).ToList();
        var tails = Enumerable.Range(0, steps - hits).Select(_ => new List<bool> { false }).ToList();
        while (heads.Count > 0 && tails.Count > 1)
        {
            int pairs = Math.Min(heads.Count, tails.Count);
            var leftover = heads.Count > pairs ? heads.Skip(pairs) : tails.Skip(pairs);
            var merged = Enumerable.Range(0, pairs).Select(index => heads[index].Concat(tails[index]).ToList()).ToList();
            tails = [.. leftover];
            heads = merged;
        }

        return [.. heads.Concat(tails).SelectMany(group => group)];
    }
}
