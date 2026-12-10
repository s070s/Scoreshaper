using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public sealed class ToolSearchTests
{
    private static List<string> Labels(string text) => [.. ToolSearch.Find(EditorTools.Registry, text).Select(tool => tool.Label)];

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyText_GivesEveryTool_InMenuOrder(string text) =>
        Assert.Equal(EditorTools.Registry.All.Select(tool => tool.Label), Labels(text));

    [Fact]
    public void NameStartingWithTheText_ComesFirst_ThenOtherNamesHoldingIt()
    {
        var found = Labels("transpose");

        Assert.Equal(["Transpose Diatonically", "Transpose Selection"], found.Take(2));
    }

    [Fact]
    public void EveryTypedWord_MustStartAWordOfTheName_InAnyOrderAndCase()
    {
        Assert.Equal("Select by Pitch", Labels("PITCH sel")[0]);
        Assert.Equal("Select by Pitch", Labels("select by pitch...")[0]);
    }

    [Fact]
    public void AToolIsFoundByItsGroup_AfterToolsFoundByName()
    {
        var found = Labels("velocity");
        var byName = EditorTools.Registry.All.Where(tool => tool.Label.Contains("Velocity", StringComparison.OrdinalIgnoreCase)).Select(tool => tool.Label).ToList();

        Assert.NotEmpty(byName);
        Assert.Equal(byName.Order(), found.Take(byName.Count).Order());
        Assert.All(found, label => Assert.Contains("velocity", Describe(label), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TextNowhere_FindsNothing() => Assert.Empty(Labels("zzzz"));

    private static string Describe(string label)
    {
        var tool = EditorTools.Registry.All.Single(candidate => candidate.Label == label);
        return $"{tool.Label} {tool.Group} {tool.Key.Words}";
    }
}
