using System.Runtime.CompilerServices;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Validation;

/// <summary>One jump that cannot be played: its bar and the plain sentence (without the bar number, so the same jump can be told apart after bars move).</summary>
public sealed record JumpProblem(MasterBar Bar, string Sentence)
{
    /// <summary>The sentence with the bar's number.</summary>
    public string Text => $"{Sentence} (bar {Bar.Index + 1}).";

    /// <summary>The sentence for the save warning of a problem the opened file already had.</summary>
    public string WarningPart => $"{Sentence} (bar {Bar.Index + 1}, as in the opened file)";
}

/// <summary>
/// The jumps of a song (Guitar Pro's directions: D.C., D.S., To Coda): a bar carries one jump instruction, and the jump needs its places. A D.S. needs its Segno in an
/// earlier bar, a "to" jump its Coda in a later bar, and an "al" jump its Fine or Coda somewhere in the song; a D.C. goes back to bar 1, so a D.C. in bar 1 would loop for ever.
/// The Coda that an "al Coda" jump reaches through its To Coda must stand after the bar with the jump, else the song would come to the same jump again and again.
/// </summary>
public static class JumpCheck
{
    /// <summary>One jump: its words, the sign it jumps back to (earlier in the song), the sign it leaves for (later in the song), the sign it ends at (anywhere), and whether it goes back to the first bar.</summary>
    private sealed record JumpRule(string Words, Direction? EarlierSign, Direction? LaterSign, Direction? AnySign, bool GoesToStart);

    private static readonly Dictionary<Direction, JumpRule> Rules = new()
    {
        [Direction.JumpDaCapo] = new("D.C.", null, null, null, true),
        [Direction.JumpDaCapoAlCoda] = new("D.C. al Coda", null, null, Direction.TargetCoda, true),
        [Direction.JumpDaCapoAlDoubleCoda] = new("D.C. al Double Coda", null, null, Direction.TargetDoubleCoda, true),
        [Direction.JumpDaCapoAlFine] = new("D.C. al Fine", null, null, Direction.TargetFine, true),
        [Direction.JumpDalSegno] = new("D.S.", Direction.TargetSegno, null, null, false),
        [Direction.JumpDalSegnoAlCoda] = new("D.S. al Coda", Direction.TargetSegno, null, Direction.TargetCoda, false),
        [Direction.JumpDalSegnoAlDoubleCoda] = new("D.S. al Double Coda", Direction.TargetSegno, null, Direction.TargetDoubleCoda, false),
        [Direction.JumpDalSegnoAlFine] = new("D.S. al Fine", Direction.TargetSegno, null, Direction.TargetFine, false),
        [Direction.JumpDalSegnoSegno] = new("D.S.S.", Direction.TargetSegnoSegno, null, null, false),
        [Direction.JumpDalSegnoSegnoAlCoda] = new("D.S.S. al Coda", Direction.TargetSegnoSegno, null, Direction.TargetCoda, false),
        [Direction.JumpDalSegnoSegnoAlDoubleCoda] = new("D.S.S. al Double Coda", Direction.TargetSegnoSegno, null, Direction.TargetDoubleCoda, false),
        [Direction.JumpDalSegnoSegnoAlFine] = new("D.S.S. al Fine", Direction.TargetSegnoSegno, null, Direction.TargetFine, false),
        [Direction.JumpDaCoda] = new("To Coda", null, Direction.TargetCoda, null, false),
        [Direction.JumpDaDoubleCoda] = new("To Double Coda", null, Direction.TargetDoubleCoda, null, false),
    };

    private static readonly Dictionary<Direction, string> SignWords = new()
    {
        [Direction.TargetSegno] = "Segno",
        [Direction.TargetSegnoSegno] = "Segno Segno",
        [Direction.TargetCoda] = "Coda",
        [Direction.TargetDoubleCoda] = "Double Coda",
        [Direction.TargetFine] = "Fine",
    };

    /// <summary>The words of a jump instruction ("D.S. al Coda") or of a target sign ("Segno").</summary>
    public static string Words(Direction direction) => Rules.TryGetValue(direction, out var rule) ? rule.Words : SignWords[direction];

    /// <summary>Every jump instruction a bar can carry.</summary>
    public static IEnumerable<Direction> Instructions => Rules.Keys;

    /// <summary>Every target sign a jump goes to (Segno, Segno Segno, Coda, Double Coda, Fine).</summary>
    public static IEnumerable<Direction> Targets => SignWords.Keys;

    /// <summary>Whether the jump goes back to the first bar (a D.C.).</summary>
    internal static bool GoesToStart(Direction jump) => Rules[jump].GoesToStart;

    /// <summary>The target signs the jump uses.</summary>
    internal static IEnumerable<Direction> SignsOf(Direction jump) =>
        new[] { Rules[jump].EarlierSign, Rules[jump].LaterSign, Rules[jump].AnySign }.OfType<Direction>();

    /// <summary>The first and last bar the jump of the bar at <paramref name="index"/> plays between; null when a sign it needs is missing.</summary>
    internal static (int First, int Last)? PlacesOf(IList<MasterBar> bars, int index, Direction jump)
    {
        var rule = Rules[jump];
        var places = new List<int?> { index };
        if (rule.GoesToStart || rule.EarlierSign is not null)
        {
            places.Add(StartOf(bars, index, rule));
        }

        if (rule.LaterSign is { } later)
        {
            places.Add(FirstFrom(bars, index + 1, later));
        }

        if (rule.AnySign is { } any)
        {
            places.Add(EndSignOf(bars, StartOf(bars, index, rule) ?? 0, any));
        }

        return places.Contains(null) ? null : (places.Min()!.Value, places.Max()!.Value);
    }

    /// <summary>The Fine or Coda the player reaches from the bar it went back to; a Coda is looked for from the To Coda on.</summary>
    private static int? EndSignOf(IList<MasterBar> bars, int from, Direction sign)
    {
        bool isCoda = sign is Direction.TargetCoda or Direction.TargetDoubleCoda;
        int searchFrom = isCoda ? FirstFrom(bars, from, ToCodaOf(sign)) ?? from : from;
        return FirstFrom(bars, searchFrom, sign) ?? LastUpTo(bars, searchFrom, sign);
    }

    /// <summary>Whether the bar carries a jump instruction (D.C., D.S., To Coda).</summary>
    public static bool HasJump(MasterBar masterBar) => Rules.Keys.Any(jump => masterBar.Directions?.Has(jump) == true);

    /// <summary>The first jump that cannot be played as a plain sentence ("D.S. needs a Segno earlier in the song (bar 9)."), or "" when every jump can.</summary>
    public static string Problem(Score score) => Problems(score).FirstOrDefault()?.Text ?? "";

    // The jumps that could not be played when a song was opened: a song the musician only opened must still save, so only new problems refuse a save.
    private static readonly ConditionalWeakTable<Score, List<JumpProblem>> OpenedWith = new();

    /// <summary>Remembers the jump problems the song has now (called when a song file is opened).</summary>
    public static void RememberOpened(Score score) => OpenedWith.AddOrUpdate(score, Problems(score));

    /// <summary>Whether this problem was already in the song when it was opened.</summary>
    public static bool WasOpenedWith(Score score, JumpProblem problem) => OpenedWith.TryGetValue(score, out var before) && before.Contains(problem);

    /// <summary>
    /// Gives a copy of the song the problems its source was opened with: the same sentence in the bar with the same number. A jump broken after opening is
    /// not among them, so it still refuses a save of the copy.
    /// </summary>
    public static void CopyOpened(Score source, Score copy)
    {
        if (!OpenedWith.TryGetValue(source, out var before))
        {
            return;
        }

        var kept = Problems(copy).Where(problem => before.Any(old => old.Bar.Index == problem.Bar.Index && old.Sentence == problem.Sentence)).ToList();
        OpenedWith.AddOrUpdate(copy, kept);
    }

    /// <summary>Every jump that cannot be played, in song order.</summary>
    public static List<JumpProblem> Problems(Score score)
    {
        var problems = new List<JumpProblem>();
        var bars = score.MasterBars;
        for (int index = 0; index < bars.Count; index++)
        {
            var jumps = Rules.Where(rule => bars[index].Directions?.Has(rule.Key) == true).ToList();
            if (jumps.Count > 1)
            {
                problems.Add(new JumpProblem(bars[index], $"A bar can carry one jump, but this one has {string.Join(" and ", jumps.Select(jump => jump.Value.Words))}"));
            }

            problems.AddRange(jumps.Take(1).Select(jump => Check(bars, index, jump.Value)).OfType<JumpProblem>());
        }

        return problems;
    }

    private static JumpProblem? Check(IList<MasterBar> bars, int index, JumpRule rule)
    {
        var bar = bars[index];
        if (rule.GoesToStart && index == 0)
        {
            return new JumpProblem(bar, $"{rule.Words} in the first bar would go back to the same bar and loop for ever");
        }

        if (rule.EarlierSign is { } earlier && !Has(bars, 0, index, earlier))
        {
            return new JumpProblem(bar, $"{rule.Words} needs a {SignWords[earlier]} earlier in the song");
        }

        if (rule.LaterSign is { } later && !Has(bars, index + 1, bars.Count, later))
        {
            return new JumpProblem(bar, $"{rule.Words} needs a {SignWords[later]} later in the song");
        }

        if (rule.AnySign is { } any && !Has(bars, 0, bars.Count, any))
        {
            return new JumpProblem(bar, $"{rule.Words} needs a {SignWords[any]} in the song");
        }

        return EndlessCoda(bars, index, rule);
    }

    /// <summary>
    /// The first "al Coda" jump that would make the song go round for ever, as a sentence, or "". alphaTab's MIDI writer would never end on it,
    /// so it is asked before any MIDI is made.
    /// </summary>
    public static string EndlessProblem(Score score)
    {
        var bars = score.MasterBars;
        var endless = Enumerable.Range(0, bars.Count)
            .SelectMany(index => Rules.Where(rule => bars[index].Directions?.Has(rule.Key) == true).Select(rule => EndlessCoda(bars, index, rule.Value)))
            .OfType<JumpProblem>();
        return endless.FirstOrDefault()?.Text ?? "";
    }

    /// <summary>
    /// The "al Coda" jumps that have no To Coda to leave from, so the music plays straight on and never goes to the Coda. Only a hint for the Jump window:
    /// no save is refused for it, because an opened file may lack the sign.
    /// </summary>
    public static List<JumpProblem> MissingToCoda(Score score)
    {
        var bars = score.MasterBars;
        return [.. Enumerable.Range(0, bars.Count)
            .SelectMany(index => Rules.Where(rule => bars[index].Directions?.Has(rule.Key) == true).Select(rule => MissingToCoda(bars, index, rule.Value)))
            .OfType<JumpProblem>()];
    }

    private static JumpProblem? MissingToCoda(IList<MasterBar> bars, int index, JumpRule rule)
    {
        if (rule.AnySign is not (Direction.TargetCoda or Direction.TargetDoubleCoda))
        {
            return null;
        }

        var coda = rule.AnySign.Value;
        var toCoda = ToCodaOf(coda);
        return FirstFrom(bars, StartOf(bars, index, rule) ?? 0, toCoda) is null
            ? new JumpProblem(bars[index], $"{rule.Words} needs a {Words(toCoda)} where the music leaves for the {SignWords[coda]}")
            : null;
    }

    private static Direction ToCodaOf(Direction coda) => coda == Direction.TargetCoda ? Direction.JumpDaCoda : Direction.JumpDaDoubleCoda;

    /// <summary>The bar the player goes back to: the Segno (the nearest one before the jump, else after it), or the first bar for a D.C.; null without the Segno.</summary>
    private static int? StartOf(IList<MasterBar> bars, int index, JumpRule rule) =>
        rule.EarlierSign is { } sign ? LastUpTo(bars, index, sign) ?? FirstFrom(bars, index, sign) : 0;

    /// <summary>
    /// Goes the way alphaTab's player goes: back to the sign (the nearest one before the jump, else after it), on to the first To Coda, then to the first
    /// Coda from there on, else the nearest one before. A Coda at or before the jump's bar leads to the jump again.
    /// </summary>
    private static JumpProblem? EndlessCoda(IList<MasterBar> bars, int index, JumpRule rule)
    {
        if (rule.AnySign is not (Direction.TargetCoda or Direction.TargetDoubleCoda))
        {
            return null;
        }

        var coda = rule.AnySign.Value;
        var toCoda = ToCodaOf(coda);
        if (StartOf(bars, index, rule) is not { } from || FirstFrom(bars, from, toCoda) is not { } leaves)
        {
            return null;
        }

        int? target = FirstFrom(bars, leaves, coda) ?? LastUpTo(bars, leaves, coda);
        return target <= index
            ? new JumpProblem(bars[index], $"{rule.Words} would play for ever, because its {SignWords[coda]} does not stand after the bar with the jump")
            : null;
    }

    private static int? FirstFrom(IList<MasterBar> bars, int from, Direction sign) =>
        Enumerable.Range(from, bars.Count - from).Where(index => bars[index].Directions?.Has(sign) == true).Cast<int?>().FirstOrDefault();

    private static int? LastUpTo(IList<MasterBar> bars, int to, Direction sign) =>
        Enumerable.Range(0, to + 1).Where(index => bars[index].Directions?.Has(sign) == true).Cast<int?>().LastOrDefault();

    private static bool Has(IList<MasterBar> bars, int from, int to, Direction sign) =>
        Enumerable.Range(from, Math.Max(to - from, 0)).Any(index => bars[index].Directions?.Has(sign) == true);
}
