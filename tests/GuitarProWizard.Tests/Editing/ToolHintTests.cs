using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolHintTests
{
    [Fact]
    public void RowsOfButtonsAndDropDowns_NeverAskToType()
    {
        var drawnRows = EditorTools.Registry.All.SelectMany(tool => tool.Fields)
            .Where(field => field.Kind is ToolFieldKind.NoteSet or ToolFieldKind.OrderList or ToolFieldKind.StepPattern)
            .ToList();

        Assert.NotEmpty(drawnRows);
        Assert.All(drawnRows, field =>
        {
            Assert.DoesNotContain("Type", field.Explanation ?? "", StringComparison.Ordinal);
            Assert.DoesNotContain("0 2 4", field.Explanation ?? "", StringComparison.Ordinal);
        });
    }
}
