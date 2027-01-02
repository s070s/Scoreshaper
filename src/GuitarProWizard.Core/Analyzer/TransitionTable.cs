namespace GuitarProWizard.Core.Analyzer;

/// <summary>One symbol that came after another: how often, and its share in percent of everything that came there.</summary>
public sealed record NextSymbol(int Symbol, long Count, double Percentage);

/// <summary>How varied and how predictable the music is, each from 0 to 100; null when there are too few notes to say it.</summary>
public sealed record Predictability(int? Varied, int? Predictable, string Sentence);

/// <summary>Counts which symbol follows which. The tables of several tracks or songs can be joined, and a style keeps its chances in this form.</summary>
public sealed class TransitionTable(SequenceKind kind)
{
    private const int FewestNotes = 30;
    private const double Hundred = 100;
    private const int Little = 34;
    private const int Much = 67;

    private readonly Dictionary<(int From, int To), long> pairs = [];
    private readonly Dictionary<int, long> symbols = [];

    public SequenceKind Kind { get; } = kind;

    /// <summary>How often each symbol was followed by each other one.</summary>
    public IReadOnlyDictionary<(int From, int To), long> Pairs => pairs;

    /// <summary>How often each symbol occurs.</summary>
    public IReadOnlyDictionary<int, long> Symbols => symbols;

    public static TransitionTable Of(SequenceKind kind, IEnumerable<SymbolLine> lines)
    {
        var table = new TransitionTable(kind);
        foreach (var line in lines)
        {
            table.Add(line.Symbols);
        }

        return table;
    }

    public void Add(IReadOnlyList<int> line)
    {
        for (int index = 0; index < line.Count; index++)
        {
            symbols[line[index]] = symbols.GetValueOrDefault(line[index]) + 1;
            if (index > 0)
            {
                var pair = (line[index - 1], line[index]);
                pairs[pair] = pairs.GetValueOrDefault(pair) + 1;
            }
        }
    }

    public void Add(TransitionTable other)
    {
        foreach (var (symbol, count) in other.symbols)
        {
            symbols[symbol] = symbols.GetValueOrDefault(symbol) + count;
        }

        foreach (var (pair, count) in other.pairs)
        {
            pairs[pair] = pairs.GetValueOrDefault(pair) + count;
        }
    }

    /// <summary>What came after the symbol, most often first; empty when nothing did.</summary>
    public List<NextSymbol> After(int symbol)
    {
        var after = pairs.Where(pair => pair.Key.From == symbol).ToList();
        long all = after.Sum(pair => pair.Value);
        return [.. after.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key.To).Select(pair => new NextSymbol(pair.Key.To, pair.Value, pair.Value * Hundred / all))];
    }

    /// <summary>
    /// Varied: how evenly all symbols that occur are used (their entropy against that of an even use). Predictable: how much the symbol before says about the
    /// next one (the entropy that is left when it is known, against the whole).
    /// </summary>
    public Predictability Predictability()
    {
        if (symbols.Values.Sum() < FewestNotes)
        {
            return new Predictability(null, null, "Too few notes to say how varied this is.");
        }

        double entropy = Entropy(symbols.Values);
        int varied = symbols.Count == 1 ? 0 : Percent(entropy / Math.Log2(symbols.Count));
        int predictable = entropy == 0 ? (int)Hundred : Percent(1 - (EntropyOfNext() / entropy));
        return new Predictability(varied, predictable, $"{VariedWords(varied)}, and what comes next is {PredictableWords(predictable)}.");
    }

    private static int Percent(double share) => (int)Math.Round(Math.Clamp(share, 0, 1) * Hundred);

    private static string VariedWords(int varied) => varied switch
    {
        < Little => "A few symbols come most of the time",
        < Much => "Some symbols come more often than others",
        _ => "All symbols come about equally often",
    };

    private static string PredictableWords(int predictable) => predictable switch
    {
        < Little => "hard to guess",
        < Much => "partly to be guessed",
        _ => "easy to guess",
    };

    private double EntropyOfNext()
    {
        long all = pairs.Values.Sum();
        return all == 0 ? 0 : pairs.GroupBy(pair => pair.Key.From).Sum(from =>
        {
            var counts = from.Select(pair => pair.Value).ToList();
            return (double)counts.Sum() / all * Entropy(counts);
        });
    }

    /// <summary>Shannon's entropy in bits: 0 when only one thing happens, the larger the more evenly many things happen.</summary>
    private static double Entropy(IEnumerable<long> counts)
    {
        var all = counts.ToList();
        double sum = all.Sum();
        return -all.Sum(count => count / sum * Math.Log2(count / sum));
    }
}
