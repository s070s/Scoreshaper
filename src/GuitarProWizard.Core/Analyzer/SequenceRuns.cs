namespace GuitarProWizard.Core.Analyzer;

/// <summary>Where a run starts: the track, the bar as written (from 0) and the row of its first note.</summary>
public readonly record struct RunPlace(int Track, int Bar, int Row);

/// <summary>A row of symbols that occurs more than once.</summary>
public sealed record SymbolRun(IReadOnlyList<int> Symbols, IReadOnlyList<RunPlace> Places)
{
    public int Count => Places.Count;
}

/// <summary>Finds the runs of 2 to 8 symbols that occur most often.</summary>
public static class SequenceRuns
{
    public const int Shortest = 2;
    public const int Longest = 8;

    private const int NoRun = -1;

    /// <summary>
    /// The runs that occur at least twice, most often first, longer ones first among equals. A run that only ever occurs inside a longer one is left out, and
    /// of a riff longer than the longest run only its start is listed.
    /// </summary>
    public static List<SymbolRun> Find(NoteTable table, IReadOnlyList<SymbolLine> lines, int shortest = Shortest, int longest = Longest)
    {
        var runs = new List<SymbolRun>();
        var lengths = new List<RunsOfLength> { RunsOfLength.OfOne(lines) };
        // One length more than asked shows which of the longest runs are only the later part of a longer riff.
        for (int length = 2; length <= longest + 1; length++)
        {
            lengths.Add(lengths[^1].OneLonger(lines, length));
        }

        for (int length = shortest; length <= longest; length++)
        {
            var own = lengths[length - 1];
            var leftOut = own.InsideLonger(lengths[length], alsoStarts: length < longest);
            runs.AddRange(own.Listed(table, lines, length, leftOut));
        }

        return [.. runs.OrderByDescending(run => run.Count).ThenByDescending(run => run.Symbols.Count).ThenBy(run => run.Places[0].Row)];
    }

    /// <summary>The runs of one length: at each place of each line the number of the run that starts there, and how often each number occurs.</summary>
    private sealed class RunsOfLength
    {
        private readonly int[][] numberAt;

        private RunsOfLength(int[][] numberAt, List<int> counts)
        {
            this.numberAt = numberAt;
            Counts = counts;
        }

        public List<int> Counts { get; }

        public static RunsOfLength OfOne(IReadOnlyList<SymbolLine> lines) => Numbered(lines, (line, place) => (0, lines[line].Symbols[place]));

        /// <summary>A run is its own first part and one symbol more, so two numbers name it whatever its length is.</summary>
        public RunsOfLength OneLonger(IReadOnlyList<SymbolLine> lines, int length) => Numbered(
            lines, (line, place) => place + length <= lines[line].Symbols.Count ? (numberAt[line][place], lines[line].Symbols[place + length - 1]) : null);

        private static RunsOfLength Numbered(IReadOnlyList<SymbolLine> lines, Func<int, int, (int, int)?> nameAt)
        {
            var numbers = new Dictionary<(int, int), int>();
            var counts = new List<int>();
            var numberAt = new int[lines.Count][];
            for (int line = 0; line < lines.Count; line++)
            {
                numberAt[line] = new int[lines[line].Symbols.Count];
                for (int place = 0; place < numberAt[line].Length; place++)
                {
                    if (nameAt(line, place) is not { } name)
                    {
                        numberAt[line][place] = NoRun;
                        continue;
                    }

                    if (!numbers.TryGetValue(name, out int number))
                    {
                        number = counts.Count;
                        counts.Add(0);
                        numbers[name] = number;
                    }

                    counts[number]++;
                    numberAt[line][place] = number;
                }
            }

            return new RunsOfLength(numberAt, counts);
        }

        /// <summary>The runs that occur as often as a run of one symbol more that holds them.</summary>
        public HashSet<int> InsideLonger(RunsOfLength longer, bool alsoStarts)
        {
            var inside = new HashSet<int>();
            for (int line = 0; line < numberAt.Length; line++)
            {
                for (int place = 0; place + 1 < numberAt[line].Length && longer.numberAt[line][place] != NoRun; place++)
                {
                    int count = longer.Counts[longer.numberAt[line][place]];
                    int start = numberAt[line][place];
                    int end = numberAt[line][place + 1];
                    if (alsoStarts && Counts[start] == count)
                    {
                        inside.Add(start);
                    }

                    if (Counts[end] == count)
                    {
                        inside.Add(end);
                    }
                }
            }

            return inside;
        }

        public IEnumerable<SymbolRun> Listed(NoteTable table, IReadOnlyList<SymbolLine> lines, int length, HashSet<int> leftOut)
        {
            var found = new Dictionary<int, (int[] Symbols, List<RunPlace> Places)>();
            for (int line = 0; line < numberAt.Length; line++)
            {
                for (int place = 0; place < numberAt[line].Length && numberAt[line][place] != NoRun; place++)
                {
                    int run = numberAt[line][place];
                    if (Counts[run] < 2 || leftOut.Contains(run))
                    {
                        continue;
                    }

                    if (!found.TryGetValue(run, out var entry))
                    {
                        entry = ([.. lines[line].Symbols.Skip(place).Take(length)], []);
                        found[run] = entry;
                    }

                    int row = lines[line].Rows[place];
                    entry.Places.Add(new RunPlace(lines[line].Track, table.Value(NoteProperty.Bar, row), row));
                }
            }

            return found.Values.Select(entry => new SymbolRun(entry.Symbols, entry.Places));
        }
    }
}
