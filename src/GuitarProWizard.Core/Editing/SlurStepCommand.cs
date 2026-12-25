using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A command of the user together with what keeps slurs on notes after it (<see cref="SlurFollowsDelete.ApplyNear"/>): one undo step, described as the
/// command. The history makes one only when a slur had to change. Undo takes the slur marks back first; Apply runs both again.
/// </summary>
internal sealed class SlurStepCommand : IEditCommand
{
    private readonly SlurFollowsDelete slurs = new();

    internal SlurStepCommand(IEditCommand inner) => Inner = inner;

    /// <summary>The user's command, which says what kind of change this is.</summary>
    public IEditCommand Inner { get; }

    public string Description => Inner.Description;

    /// <summary>Call after a command worked: it, or it together with the slur marks that were taken off, and the result that names all changed bars.</summary>
    public static (IEditCommand Command, EditResult Result) After(Score score, IEditCommand command, EditResult result)
    {
        if (command is SlurStepCommand)
        {
            return (command, result);
        }

        var step = new SlurStepCommand(command);
        var changedBars = step.slurs.ApplyNear(score, result.ChangedBars);
        return changedBars.Count == 0 ? (command, result) : (step, Naming(result, changedBars));
    }

    public EditResult Apply(Score score)
    {
        var result = Inner.Apply(score);
        return result.Success ? Naming(result, slurs.ApplyNear(score, result.ChangedBars)) : result;
    }

    public void Undo(Score score)
    {
        slurs.Undo(score);
        Inner.Undo(score);
    }

    private static EditResult Naming(EditResult result, IReadOnlyList<int> slurBars) =>
        slurBars.Count == 0 ? result : result with { ChangedBars = [.. result.ChangedBars.Union(slurBars)] };
}
