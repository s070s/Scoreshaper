namespace GuitarProWizard.Core.Pitch;

/// <summary>The search for the strings of a chord that one hand can hold, which the batch and the Editor share.</summary>
internal static class ChordSearch
{
    /// <summary>The frets one hand reaches between its lowest and highest finger.</summary>
    public const int HandStretch = 4;

    private const int MostTries = 20_000;

    /// <summary>The frets between the lowest and the highest fretted note; open strings (fret 0) need no finger.</summary>
    public static int StretchOf(IEnumerable<int> frets)
    {
        var fretted = frets.Where(fret => fret > 0).ToList();
        return fretted.Count == 0 ? 0 : fretted.Max() - fretted.Min();
    }

    /// <summary>
    /// Tries every way to give each note one of its choices and keeps the one with the smallest cost; null when no way was found.
    /// <paramref name="tryTake"/> (note, choice) takes a choice when it is free, <paramref name="release"/> gives it back, and
    /// <paramref name="cost"/> judges the choices of all notes while they are taken.
    /// </summary>
    public static (TCost Cost, TChoice[] Chosen)? Best<TChoice, TCost>(
        IReadOnlyList<List<TChoice>> choices, Func<int, TChoice, bool> tryTake, Action<int, TChoice> release, Func<TChoice[], TCost> cost)
    {
        var chosen = new TChoice[choices.Count];
        (TCost Cost, TChoice[] Chosen)? best = null;
        int tries = 0;
        void Try(int index)
        {
            if (index == choices.Count)
            {
                var found = cost(chosen);
                if (best is null || Comparer<TCost>.Default.Compare(found, best.Value.Cost) < 0)
                {
                    best = (found, [.. chosen]);
                }

                return;
            }

            foreach (var choice in choices[index])
            {
                if (tries >= MostTries)
                {
                    return;
                }

                tries++;
                if (tryTake(index, choice))
                {
                    chosen[index] = choice;
                    Try(index + 1);
                    release(index, choice);
                }
            }
        }

        Try(0);
        return best;
    }
}
