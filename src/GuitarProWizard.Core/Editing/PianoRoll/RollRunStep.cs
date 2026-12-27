using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// One press of a run of arrow presses (<see cref="RollMoveRun"/>): the move from the notes of the first press, together with what keeps slurs on
/// notes. The run does the slur step itself, so the history adds none and the run knows its own last step.
/// </summary>
public sealed class RollRunStep(RollChangeCommand change) : IRollEditCommand
{
    private readonly SlurStepCommand slurStep = new(change);

    public string Description => change.Description;

    public IReadOnlyList<SelectedItem> Placed => change.Placed;

    public string Notice => change.Notice;

    /// <summary>Valid after Apply: the bars the step changed.</summary>
    public IReadOnlyList<int> ChangedBars { get; private set; } = [];

    public EditResult Apply(Score score)
    {
        var result = slurStep.Apply(score);
        if (result.Success)
        {
            ChangedBars = result.ChangedBars;
        }

        return result;
    }

    public void Undo(Score score) => slurStep.Undo(score);
}
