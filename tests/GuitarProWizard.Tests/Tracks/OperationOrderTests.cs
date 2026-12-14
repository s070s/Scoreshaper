using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Tests.Tracks;

public class OperationOrderTests
{
    [Theory]
    [InlineData(-1, 3, false, false)]
    [InlineData(0, 3, false, true)]
    [InlineData(1, 3, true, true)]
    [InlineData(2, 3, true, false)]
    [InlineData(0, 1, false, false)]
    public void TheFirstCannotGoUpAndTheLastCannotGoDown(int index, int count, bool canMoveUp, bool canMoveDown)
    {
        Assert.Equal(canMoveUp, OperationOrder.CanMoveUp(index));
        Assert.Equal(canMoveDown, OperationOrder.CanMoveDown(index, count));
    }
}
