using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Sets the jump instruction (D.C., D.S. and their "al" forms) and the target sign (Segno, Segno Segno, Coda, Double Coda, Fine) of one bar, for every track, as
/// one undo step named "Add jump D.S.", "Change jump D.S.", "Delete jump D.S." or "Change jump target". A bar carries one instruction, so the new one replaces the old;
/// "keep" leaves that half as it is. When the change leaves a jump that cannot be played, the result says so (a save refuses it); an "al Coda" jump that has no
/// To Coda is named too, as a hint only.
/// </summary>
/// <param name="instruction">The instruction the bar gets; null takes the instruction away.</param>
/// <param name="target">The sign the bar gets; null takes the signs away.</param>
public sealed class SetJumpCommand(int bar, Direction? instruction, Direction? target, bool keepInstruction = false, bool keepTarget = false) : IEditCommand
{
    private List<Direction> before = [];
    private string name = "Jump";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        if (bar < 0 || bar >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var masterBar = score.MasterBars[bar];
        before = [.. Held(masterBar)];
        var instructionBefore = before.Where(direction => JumpCheck.Instructions.Contains(direction)).Cast<Direction?>().FirstOrDefault();
        var failingBefore = JumpCheck.Problems(score);
        var hintsBefore = JumpCheck.MissingToCoda(score);

        Write(masterBar, before, instruction, target);
        if (before.ToHashSet().SetEquals(Held(masterBar)))
        {
            return EditResult.Refused($"Bar {bar + 1} has this jump already.");
        }

        name = NameOf(instructionBefore);
        var broken = JumpCheck.Problems(score).Where(problem => !failingBefore.Contains(problem)).Select(problem => problem.Text.TrimEnd('.')).ToList();
        string refused = broken.Count == 0 ? "" : $"This jump cannot be played yet: {string.Join("; ", broken)}. A save refuses it until it is fixed.";
        var hints = JumpCheck.MissingToCoda(score).Except(hintsBefore).Select(hint => hint.Text);
        string message = string.Join(" ", hints.Prepend(refused).Where(part => part.Length > 0));
        return new EditResult(true, message, [bar]);
    }

    public void Undo(Score score) => Put(score.MasterBars[bar], before.Contains);

    private string NameOf(Direction? instructionBefore)
    {
        if (keepInstruction)
        {
            return "Change jump target";
        }

        if (instruction is not { } now)
        {
            return instructionBefore is { } was ? $"Delete jump {JumpCheck.Words(was)}" : "Change jump target";
        }

        return instructionBefore is null ? $"Add jump {JumpCheck.Words(now)}" : $"Change jump {JumpCheck.Words(now)}";
    }

    /// <summary>The instruction and signs the bar holds, in the order the bar's set lists them.</summary>
    private static List<Direction> Held(MasterBar masterBar) =>
        [.. (masterBar.Directions?.ToArray() ?? []).Where(direction => JumpCheck.Instructions.Contains(direction) || JumpCheck.Targets.Contains(direction))];

    /// <summary>The instruction and sign the bar has now are taken off (unless kept) and the wanted ones put on.</summary>
    private void Write(MasterBar masterBar, List<Direction> held, Direction? wantedInstruction, Direction? wantedTarget) =>
        Put(masterBar, direction => JumpCheck.Instructions.Contains(direction)
            ? (keepInstruction ? held.Contains(direction) : direction == wantedInstruction)
            : (keepTarget ? held.Contains(direction) : direction == wantedTarget));

    /// <summary>
    /// Makes the bar hold exactly the directions <paramref name="wanted"/> says yes to. Those to go are taken off last-listed first and the missing ones put back in the
    /// order of <see cref="before"/>, so an undo and a redo give the same set in the same order (the set reuses freed places, and the file lists them in that order).
    /// </summary>
    private void Put(MasterBar masterBar, Func<Direction, bool> wanted)
    {
        foreach (var direction in Held(masterBar).AsEnumerable().Reverse().Where(direction => !wanted(direction)))
        {
            masterBar.Directions!.Delete(direction);
        }

        var order = before.Concat(JumpCheck.Instructions).Concat(JumpCheck.Targets).Distinct();
        foreach (var direction in order.Where(direction => wanted(direction) && masterBar.Directions?.Has(direction) != true))
        {
            masterBar.AddDirection(direction);
        }
    }
}

/// <summary>The settings and the run of the Jump window (Bar menu): the instruction and the target sign of a bar, chosen from drop-downs; None takes them away.</summary>
public static class JumpTool
{
    internal const string BarKey = "bar";
    internal const string InstructionKey = "instruction";
    internal const string TargetKey = "target";
    internal const string KeepChoice = "Keep as it is";
    internal const string NoneChoice = "None";

    private const int MostBars = 99999;

    /// <summary>The instructions the window offers (every one a bar can carry), in the order of the drop-down.</summary>
    public static readonly Direction[] Instructions =
    [
        Direction.JumpDaCapo, Direction.JumpDaCapoAlCoda, Direction.JumpDaCapoAlDoubleCoda, Direction.JumpDaCapoAlFine,
        Direction.JumpDalSegno, Direction.JumpDalSegnoAlCoda, Direction.JumpDalSegnoAlDoubleCoda, Direction.JumpDalSegnoAlFine,
        Direction.JumpDalSegnoSegno, Direction.JumpDalSegnoSegnoAlCoda, Direction.JumpDalSegnoSegnoAlDoubleCoda, Direction.JumpDalSegnoSegnoAlFine,
        Direction.JumpDaCoda, Direction.JumpDaDoubleCoda,
    ];

    /// <summary>The target signs the window offers, in the order of the drop-down.</summary>
    public static readonly Direction[] Targets =
    [
        Direction.TargetSegno, Direction.TargetSegnoSegno, Direction.TargetCoda, Direction.TargetDoubleCoda, Direction.TargetFine,
    ];

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(BarKey, "Bar", 1, 1, MostBars).Explained("The bar that gets the jump."),
        ToolField.Choice(InstructionKey, "Instruction", KeepChoice, [KeepChoice, NoneChoice, .. Instructions.Select(JumpCheck.Words)])
            .WithKeys("keep", "none", "dc", "dc-coda", "dc-double-coda", "dc-fine", "ds", "ds-coda", "ds-double-coda", "ds-fine",
                "dss", "dss-coda", "dss-double-coda", "dss-fine", "to-coda", "to-double-coda")
            .Explained("The player jumps once at the end of this bar; To Coda and To Double Coda only after a jump back."),
        ToolField.Choice(TargetKey, "Target", KeepChoice, [KeepChoice, NoneChoice, .. Targets.Select(JumpCheck.Words)])
            .WithKeys("keep", "none", "segno", "segno-segno", "coda", "double-coda", "fine")
            .Explained("The sign on this bar that a jump goes to or ends at."),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the song's own jump.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens with the jump of the cursor's bar; a bar with several instructions or signs keeps them.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        int bar = screen.Cursor.BarInSong;
        return [(BarKey, (bar + 1).ToString(CultureInfo.InvariantCulture)), .. ListsOf(screen.Score.MasterBars[bar])];
    }

    /// <summary>
    /// The two lists follow Bar: one that the person did not change shows what the typed bar holds, so OK does not take that away. Called once when the
    /// window opens; the function it gives is asked after every change.
    /// </summary>
    public static Func<ToolValues, IReadOnlyList<(string Key, string Text)>> FollowBar(EditorScreen screen)
    {
        var bars = screen.Score.MasterBars;
        // What the window itself put in the lists: a list that differs from it was chosen by the person.
        var filled = StartWith(screen).ToDictionary(pair => pair.Key, pair => pair.Text);
        return values =>
        {
            int bar = values.Int(BarKey) - 1;
            // A number that is only half typed names no bar yet.
            return bar < 0 || bar >= bars.Count ? [] : FillUntouched(bars[bar], values, filled);
        };
    }

    private static List<(string Key, string Text)> FillUntouched(MasterBar masterBar, ToolValues values, Dictionary<string, string> filled)
    {
        var changed = new List<(string Key, string Text)>();
        foreach (var (key, words) in ListsOf(masterBar))
        {
            if (words != filled[key] && values.Text(key) == filled[key])
            {
                filled[key] = words;
                changed.Add((key, words));
            }
        }

        return changed;
    }

    /// <summary>The words of the two lists for a bar.</summary>
    private static List<(string Key, string Text)> ListsOf(MasterBar masterBar) =>
    [
        (InstructionKey, ChoiceOf(masterBar, JumpCheck.Instructions, Instructions)),
        (TargetKey, ChoiceOf(masterBar, JumpCheck.Targets, Targets)),
    ];

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string instruction = values.Text(InstructionKey);
        string target = values.Text(TargetKey);
        return screen.Apply(new SetJumpCommand(values.Int(BarKey) - 1, Pick(Instructions, instruction), Pick(Targets, target), instruction == KeepChoice, target == KeepChoice));
    }

    private static Direction? Pick(Direction[] offered, string words) => offered.Cast<Direction?>().FirstOrDefault(direction => JumpCheck.Words(direction!.Value) == words);

    private static string ChoiceOf(MasterBar masterBar, IEnumerable<Direction> all, Direction[] offered)
    {
        var held = all.Where(direction => masterBar.Directions?.Has(direction) == true).ToList();
        if (held.Count == 0)
        {
            return NoneChoice;
        }

        return held.Count == 1 && offered.Contains(held[0]) ? JumpCheck.Words(held[0]) : KeepChoice;
    }
}
