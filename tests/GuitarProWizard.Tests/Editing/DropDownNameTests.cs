namespace GuitarProWizard.Tests.Editing;

/// <summary>R9-K15-001 and R9-K15-002: both drop-downs of a note have a name, and a plain list is no stop for Tab.</summary>
public class DropDownNameTests
{
    [Fact]
    public void BothDropDownsOfANote_AreNamed()
    {
        string method = AppSource.Method(AppSource.File("ToolDialog.xaml.cs"), "private (FrameworkElement, Control, Func<string>, Action<string>) MakePitch(");

        Assert.Contains("AutomationProperties.SetName(names, field.Label);", method);
        Assert.Contains("AutomationProperties.SetName(octaves, $\"{field.Label} octave\");", method);
    }

    [Fact]
    public void APlainList_IsNoStopOfItsOwn_OutsideATooltip()
    {
        var lists = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants()
                .Where(element => element.Name.LocalName == "ItemsControl" && !element.Ancestors().Any(parent => parent.Name.LocalName == "ToolTip"))
                .Select(list => (file.Name, List: list)))
            .ToList();

        Assert.NotEmpty(lists);
        var stops = lists
            .Where(entry => entry.List.Attribute("IsTabStop")?.Value != "False" && entry.List.Attribute("Focusable")?.Value != "False")
            .Select(entry => $"{entry.Name}: {entry.List.FirstAttribute?.Value}");
        Assert.Empty(stops);
    }
}
