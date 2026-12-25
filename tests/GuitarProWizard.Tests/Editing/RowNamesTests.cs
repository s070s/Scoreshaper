namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C18-008: a control in a repeated row is named after its row.</summary>
public class RowNamesTests
{
    // There is one tuning field in a panel, so its button needs no row in its name.
    private static readonly string[] OnlyOnce = ["Change tuning"];

    [Fact]
    public void NoControlInARowTemplate_HasAFixedName()
    {
        var fixedNames = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants()
                .Where(element => element.Name.LocalName == "DataTemplate")
                .SelectMany(template => template.Descendants())
                .Select(element => (string?)element.Attribute("AutomationProperties.Name"))
                .Where(name => name is not null && !name.StartsWith('{') && !OnlyOnce.Contains(name))
                .Select(name => $"{file.Name}: {name}"));

        Assert.Empty(fixedNames);
    }
}
