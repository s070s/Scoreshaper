using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The next press of a run: it takes the press before (<paramref name="before"/>) back and does <paramref name="now"/>, the same move with the whole
/// distance so far (nothing when that distance is 0, then <paramref name="placedWhenTakenBack"/> names the notes that are back). One undo step: Undo
/// gives the state of the press before. <see cref="EditHistory.Do"/> takes it as two edits, so the unsure notes follow the song.
/// </summary>
public sealed class ReplaceLastStepCommand(IEditCommand before, IEditCommand? now, IReadOnlyList<SelectedItem>? placedWhenTakenBack = null) : IRollEditCommand
{
    private readonly string description = (now ?? before).Description;
    // The first bar of a choice that replaces the choice before (StretchChoice); null for a run of arrow presses.
    private readonly int? stretchStart = now is SlurStepCommand { Inner: IStretchCommand stretch } ? stretch.FirstBar : null;
    // Null also after a choice turned out to be only the taking back.
    private IEditCommand? nowStep = now;

    public string Description => description;

    public IReadOnlyList<SelectedItem> Placed => nowStep is null ? placedWhenTakenBack ?? [] : (nowStep as IRollEditCommand)?.Placed ?? [];

    public string Notice => (nowStep as IRollEditCommand)?.Notice ?? "";

    /// <summary>The new command as it is applied, with its slur step when it has one.</summary>
    internal IEditCommand? NowStep => nowStep;

    /// <summary>The move with the whole distance, or the new choice; null when the song goes back to where it was.</summary>
    internal IEditCommand? Now => nowStep is SlurStepCommand step ? step.Inner : nowStep;

    /// <summary>A time signature, key, clef or loudness chosen again: it can change the number of bars, so the whole window is drawn anew.</summary>
    internal bool IsStretchChoice => stretchStart is not null;

    /// <summary>Valid after the step before was taken back: the bars that this wrote again.</summary>
    internal IReadOnlyList<int> TakenBackBars { get; private set; } = [];

    public EditResult Apply(Score score)
    {
        TakeBack(score);
        return ApplyNow(score);
    }

    public void Undo(Score score)
    {
        nowStep?.Undo(score);
        before.Apply(score);
    }

    /// <summary>Takes the press before back, as Undo does.</summary>
    internal void TakeBack(Score score)
    {
        before.Undo(score);
        RollSustainPedals.DropHoldsOfNothing(score);
        TakenBackBars = stretchStart is { } first
            ? [.. Enumerable.Range(first, Math.Max(score.MasterBars.Count - first, 0))]
            : (before as RollRunStep)?.ChangedBars ?? [];
    }

    /// <summary>Call after <see cref="TakeBack"/>. A refused move leaves the song with the press before made again.</summary>
    internal EditResult ApplyNow(Score score)
    {
        var takenBack = TakenBackBars;
        if (nowStep is null)
        {
            return EditResult.Done(takenBack);
        }

        var result = nowStep.Apply(score);
        if (!result.Success && Now is IStretchCommand { IsThereAlready: true })
        {
            // Without the step before, the song has the chosen value here already: taking it back is the whole choice.
            nowStep = null;
            return EditResult.Done(takenBack);
        }

        if (!result.Success)
        {
            before.Apply(score);
            return result;
        }

        return result with { ChangedBars = [.. result.ChangedBars.Union(takenBack).Order()] };
    }
}
