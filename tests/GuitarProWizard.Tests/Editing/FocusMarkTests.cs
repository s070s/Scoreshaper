using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C14-014 and R1-C18-011: a button style with a template of its own loses the theme's focus outline, so it sets one.</summary>
public class FocusMarkTests
{
    private static readonly string[] ButtonTypes = ["Button", "ToggleButton", "RadioButton", "ListBoxItem"];

    private static XElement AppXaml() => AppSource.XamlFiles().Single(file => file.Name == "App.xaml").Document.Root!;

    private static bool Sets(XElement style, string property) =>
        style.Elements().Any(element => element.Name.LocalName == "Setter" && element.Attribute("Property")?.Value == property);

    [Fact]
    public void EveryOwnButtonTemplate_HasTheFocusMark()
    {
        var styles = AppXaml().Descendants()
            .Where(element => element.Name.LocalName == "Style" && ButtonTypes.Contains(element.Attribute("TargetType")?.Value) && Sets(element, "Template"))
            .ToList();

        Assert.True(styles.Count >= 6, "the own button styles of App.xaml");
        Assert.All(styles, style => Assert.True(Sets(style, "FocusVisualStyle"), style.Attributes().First().Value));
    }

    [Fact]
    public void TheFocusMark_IsInAppXaml_ForTheSettingsListsToo()
    {
        Assert.Contains("<Style x:Key=\"ListFocus\">", AppSource.File("App.xaml"));
        Assert.DoesNotContain("<Style x:Key=\"ListFocus\">", AppSource.File("SettingsPageStyles.xaml"));
    }

    [Fact]
    public void TheNotesStrip_HasTheFocusMarkToo()
    {
        Assert.Contains("SetResourceReference(FocusVisualStyleProperty, \"ListFocus\");", AppSource.File("PartPreview.cs"));
    }
}
