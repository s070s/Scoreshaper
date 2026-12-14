namespace GuitarProWizard.Core.Tracks;

/// <summary>Where a track change can move in the list: the first cannot go up and the last cannot go down.</summary>
public static class OperationOrder
{
    /// <summary>index is the place in the list from 0, or -1 when the row is not in it.</summary>
    public static bool CanMoveUp(int index) => index > 0;

    public static bool CanMoveDown(int index, int count) => index >= 0 && index < count - 1;
}
