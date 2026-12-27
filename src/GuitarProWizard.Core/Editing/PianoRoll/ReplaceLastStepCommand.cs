using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The next press of a run: it takes the press before (<paramref name="before"/>) back and does <paramref name="now"/>, the same move with the whole
/// distance so far (nothing when that distance is 0, then <paramref name="placedWhenTakenBack"/> names the notes that are back). One undo step: Undo
/// gives the state of the press before. <see cref="EditHistory.Do"/> takes it as two edits, so the unsure notes follow the song.
/// </summary>
public sealed class ReplaceLastStepCommand(IEditCommand before, IEditCommand? now, IReadOnlyList<SelectedItem>? placedWhenTakenBack = null) : IRollEditCommand
{
    public string Description => (now ?? before).Description;

    public IReadOnlyList<SelectedItem> Placed => now is null ? placedWhenTakenBack ?? [] : (now as IRollEditCommand)?.Placed ?? [];

    public string Notice => (now as IRollEditCommand)?.Notice ?? "";

    /// <summary>The move with the whole distance; null when the notes go back to where they were.</summary>
    internal IEditCommand? Now => now;

    /// <summary>The bars of the press before, which are written again when it is taken back.</summary>
    internal IReadOnlyList<int> TakenBackBars => (before as RollRunStep)?.ChangedBars ?? [];

    public EditResult Apply(Score score)
    {
        TakeBack(score);
        return ApplyNow(score);
    }

    public void Undo(Score score)
    {
        now?.Undo(score);
        before.Apply(score);
    }

    /// <summary>Takes the press before back, as Undo does.</summary>
    internal void TakeBack(Score score)
    {
        before.Undo(score);
        RollSustainPedals.DropHoldsOfNothing(score);
    }

    /// <summary>Call after <see cref="TakeBack"/>. A refused move leaves the song with the press before made again.</summary>
    internal EditResult ApplyNow(Score score)
    {
        var takenBack = TakenBackBars;
        if (now is null)
        {
            return EditResult.Done(takenBack);
        }

        var result = now.Apply(score);
        if (!result.Success)
        {
            before.Apply(score);
            return result;
        }

        return result with { ChangedBars = [.. result.ChangedBars.Union(takenBack).Order()] };
    }
}
