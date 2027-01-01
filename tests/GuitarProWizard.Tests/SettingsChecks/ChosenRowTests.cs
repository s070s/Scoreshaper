using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The chosen line of a list is seen and read with a contrast theme too (R13-U09-003).</summary>
public class ChosenRowTests
{
    private static string Between(string source, string start, string end)
    {
        int from = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"{start} is not in the file.");
        return source[from..source.IndexOf(end, from, StringComparison.Ordinal)];
    }

    [Fact]
    public void TheSecondTextOfAChosenLine_TakesTheColourOfTheLine()
    {
        string style = Between(AppSource.File("App.xaml"), "x:Key=\"ListSecondText\"", "</Style>");

        Assert.Contains("Binding=\"{Binding IsSelected, RelativeSource={RelativeSource AncestorType=ListBoxItem}}\" Value=\"True\"", style);
        Assert.Contains("Value=\"{Binding Foreground, RelativeSource={RelativeSource AncestorType=ListBoxItem}}\"", style);
    }

    [Theory]
    [InlineData("KeyText")]
    [InlineData("Group")]
    public void TheKeyAndTheGroupOfAFoundTool_NameNoColourOfTheirOwn(string text)
    {
        string line = Between(AppSource.File("EditorView.xaml"), $"<TextBlock DockPanel.Dock=\"Right\" Text=\"{{Binding {text}}}\"", "/>");

        Assert.Contains("Style=\"{StaticResource ListSecondText}\"", line);
        Assert.DoesNotContain("Foreground", line);
    }

    [Fact]
    public void TheDescriptionOfAPreset_FollowsTheChosenLineToo()
    {
        string description = Between(AppSource.File("MainWindow.xaml"), "<TextBlock Text=\"{Binding Description}\" TextWrapping", "</TextBlock>");

        Assert.Contains("BasedOn=\"{StaticResource ListSecondText}\"", description);
        Assert.DoesNotContain("<TextBlock Text=\"{Binding Description}\" Style=", AppSource.File("MainWindow.xaml"));
    }

    [Fact]
    public void TheChosenSongOfTheFilesPanel_HasABarAndNoGround()
    {
        string row = Between(AppSource.File("App.xaml"), "x:Key=\"FileTreeItem\"", "x:Key=\"FileTree\"");
        string chosen = Between(row, "<Trigger Property=\"IsSelected\" Value=\"True\">", "</Trigger>");

        Assert.Contains("TargetName=\"ChosenBar\" Property=\"Visibility\" Value=\"Visible\"", chosen);
        Assert.DoesNotContain("Background", chosen);
        Assert.Contains("<Border x:Name=\"ChosenBar\" Width=\"3\" Height=\"16\"", row);
    }
}
