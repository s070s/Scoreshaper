using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R3-D11-001: the toolbar toggles turn their content into an icon text, so a drawing as content shows as its type name.</summary>
public class StampPreviewButtonTests
{
    [Fact]
    public void AToolbarToggle_WithADrawing_HasItInAContentTemplateOfItsOwn()
    {
        var toggles = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants().Where(IsToolbarToggle).Select(toggle => (file.Name, Toggle: toggle)))
            .ToList();

        Assert.NotEmpty(toggles);
        Assert.All(toggles, entry => Assert.True(!HasDrawnContent(entry.Toggle) || HasOwnContentTemplate(entry.Toggle),
            $"{entry.Name}: {entry.Toggle.Attribute("AutomationProperties.Name")?.Value}"));
    }

    private static bool IsToolbarToggle(XElement element) =>
        element.Name.LocalName == "ToggleButton" && element.Attribute("Style")?.Value == "{StaticResource ToolbarToggle}";

    // A child with a dot in its name sets a property; any other child is the content.
    private static bool HasDrawnContent(XElement toggle) => toggle.Elements().Any(child => !child.Name.LocalName.Contains('.'));

    private static bool HasOwnContentTemplate(XElement toggle) => toggle.Elements().Any(child => child.Name.LocalName == "ToggleButton.ContentTemplate");
}
