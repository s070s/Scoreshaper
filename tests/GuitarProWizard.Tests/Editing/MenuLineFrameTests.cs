namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-U09-014: the chosen line of a menu has a frame, not only a faint tint.</summary>
public class MenuLineFrameTests
{
    [Theory]
    [InlineData("IconMenuItem")]
    [InlineData("MenuBarTopItem")]
    public void TheChosenMenuLine_HasAStrongFrame(string key)
    {
        string xaml = AppSource.File("App.xaml");
        string style = xaml[xaml.IndexOf($"<Style x:Key=\"{key}\"", StringComparison.Ordinal)..];
        int start = style.IndexOf("<Trigger Property=\"IsHighlighted\"", StringComparison.Ordinal);
        string trigger = style[start..style.IndexOf("</Trigger>", start, StringComparison.Ordinal)];

        Assert.Contains("Property=\"BorderBrush\" Value=\"{DynamicResource ControlStrongStrokeColorDefaultBrush}\"", trigger);
        Assert.Contains("BorderThickness=\"1\"", style[..start]);
    }
}
