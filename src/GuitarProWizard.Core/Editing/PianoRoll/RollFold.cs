namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Fold to scale (FR-I10): the rows of a scale's notes only, from the lowest pitch up. Like the rows of a drum staff, a <em>slot</em> is the number of a row
/// counted from the bottom (0 = bottom row); <see cref="RollViewport"/> uses slots for its vertical axis while <see cref="RollViewport.Fold"/> is set, so what is
/// drawn, clicked and scrolled follows the folded rows. It is a view only: no note changes.
/// </summary>
public sealed class RollFold
{
    private readonly List<int> pitchesBottomUp;

    private RollFold(List<int> pitchesBottomUp)
    {
        this.pitchesBottomUp = pitchesBottomUp;
    }

    public int Count => pitchesBottomUp.Count;

    /// <summary>The rows of the scale's notes, pitches 0 to 127.</summary>
    public static RollFold Of(RollScale scale) =>
        new([.. Enumerable.Range(0, RollViewport.MaxPitch + 1).Where(scale.Contains)]);

    /// <summary>The row of the pitch counted from the bottom, or null when the pitch is outside the scale (its row is hidden).</summary>
    public int? SlotOf(int pitch)
    {
        int index = pitchesBottomUp.BinarySearch(pitch);
        return index < 0 ? null : index;
    }

    /// <summary>The row of the pitch, or of the nearest shown row (the one above when two are as near) when the pitch is hidden: where a view puts its middle.</summary>
    public int SlotNear(int pitch)
    {
        if (pitchesBottomUp.Count == 0)
        {
            return 0;
        }

        int index = pitchesBottomUp.BinarySearch(pitch);
        if (index >= 0)
        {
            return index;
        }

        int firstAbove = ~index;
        if (firstAbove >= pitchesBottomUp.Count)
        {
            return pitchesBottomUp.Count - 1;
        }

        if (firstAbove == 0)
        {
            return 0;
        }

        bool isAboveNearer = pitchesBottomUp[firstAbove] - pitch <= pitch - pitchesBottomUp[firstAbove - 1];
        return isAboveNearer ? firstAbove : firstAbove - 1;
    }

    /// <summary>The pitch of the row counted from the bottom, or null when there is no such row.</summary>
    public int? PitchAtSlot(int slot) => slot >= 0 && slot < Count ? pitchesBottomUp[slot] : null;
}
