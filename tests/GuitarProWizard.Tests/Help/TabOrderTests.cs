using System.Globalization;
using System.Xml.Linq;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>
/// A part docked at the right is written before the box beside it, and Tab follows the order of writing. Such a panel sets the order
/// itself, so Tab reaches each box before its button, as the guide says.
/// </summary>
public class TabOrderTests
{
    private static readonly string[] Boxes = ["TextBox", "ComboBox"];

    [Fact]
    public void EveryPanelWithAButtonWrittenBeforeItsBox_GivesTheBoxTheFirstTabStop()
    {
        var panels = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants().Where(HasAPartWrittenBeforeItsBox).Select(panel => (file.Name, Panel: panel)))
            .ToList();

        Assert.True(panels.Count >= 12, $"Only {panels.Count} such panels were found.");
        foreach (var (name, panel) in panels)
        {
            var docked = panel.Elements().First();
            var box = panel.Elements().Skip(1).SelectMany(element => element.DescendantsAndSelf()).First(IsBox);
            string where = $"{name}: {docked.Attribute("AutomationProperties.Name")?.Value}";

            Assert.True(panel.Attribute("KeyboardNavigation.TabNavigation")?.Value == "Local", where);
            Assert.True(TabIndexOf(box) == 0, where);
            Assert.True(TabIndexOf(docked) > 0, where);
        }
    }

    [Theory]
    [InlineData("TuningWindow.xaml.cs", "box.TabIndex = 0;\n        hear.TabIndex = 1;")]
    [InlineData("ToolDialog.xaml.cs", "seedBox.TabIndex = 0;\n        button.TabIndex = 1;")]
    public void RowsMadeInCode_SetTheSameOrder(string file, string order) =>
        Assert.Contains(order, AppSource.File(file), StringComparison.Ordinal);

    private static bool IsBox(XElement element) => Boxes.Contains(element.Name.LocalName);

    private static bool HasAPartWrittenBeforeItsBox(XElement element)
    {
        if (element.Name.LocalName != "DockPanel" || element.Elements().FirstOrDefault() is not { } first)
        {
            return false;
        }

        bool isDockedRight = first.Attribute("DockPanel.Dock")?.Value == "Right" && first.Name.LocalName is "Button" or "ComboBox";
        return isDockedRight && element.Elements().Skip(1).SelectMany(later => later.DescendantsAndSelf()).Any(IsBox);
    }

    private static int TabIndexOf(XElement element) =>
        int.TryParse((element.Attribute("TabIndex") ?? element.Attribute("KeyboardNavigation.TabIndex"))?.Value, CultureInfo.InvariantCulture, out int index) ? index : int.MaxValue;
}
