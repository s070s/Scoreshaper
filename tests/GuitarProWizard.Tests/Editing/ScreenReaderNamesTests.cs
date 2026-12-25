using System.Text.RegularExpressions;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A fixed name for screen readers takes the place of a text, so a line whose text changes never has one (R1-C14-007).</summary>
public partial class ScreenReaderNamesTests
{
    [GeneratedRegex(@"<TextBlock\b(?:""[^""]*""|[^>""])*>")]
    private static partial Regex TextLine();

    [GeneratedRegex(@"AutomationProperties\.Name=""(?!\{)")]
    private static partial Regex FixedName();

    [GeneratedRegex(@"\sText=""\{(Binding|TemplateBinding)")]
    private static partial Regex BoundText();

    [GeneratedRegex(@"x:Name=""(\w+)""")]
    private static partial Regex ElementName();

    [Fact]
    public void NoTextLine_WithAChangingText_HasAFixedName()
    {
        string folder = AppFolder();
        var faults = new List<string>();
        foreach (string file in Directory.GetFiles(folder, "*.xaml"))
        {
            var codeFiles = Directory.GetFiles(folder, Path.GetFileNameWithoutExtension(file) + "*.cs");
            string code = string.Concat(codeFiles.Select(File.ReadAllText));
            faults.AddRange(TextLine().Matches(File.ReadAllText(file))
                .Select(match => match.Value)
                .Where(line => FixedName().IsMatch(line) && HasChangingText(line, code))
                .Select(line => $"{Path.GetFileName(file)}: {line}"));
        }

        Assert.Empty(faults);
    }

    private static bool HasChangingText(string line, string code)
    {
        var name = ElementName().Match(line);
        return BoundText().IsMatch(line) || (name.Success && code.Contains($"{name.Groups[1].Value}.Text = ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ToolDialog.xaml", "Preview: {0}")]
    [InlineData("ToolDialog.xaml", "Result: {0}")]
    [InlineData("TuningWindow.xaml", "Tuning name: {0}")]
    [InlineData("ChordBoxWindow.xaml", "Looks like: {0}")]
    [InlineData("SongCheckWindow.xaml", "Song check result: {0}")]
    [InlineData("EditorView.xaml", "Position: {0}")]
    [InlineData("EditorView.xaml", "Tempo: {0}")]
    [InlineData("PianoRollView.xaml", "Piano roll status: {0}")]
    public void TheNamedLines_AreReadWithLabelAndValue(string file, string format)
    {
        string name = $"AutomationProperties.Name=\"{{Binding Text, RelativeSource={{RelativeSource Self}}, StringFormat='{format}'}}\"";

        Assert.Contains(name, AppSource.File(file));
    }

    [Fact]
    public void TheButtonsWithAValue_SayIt()
    {
        string editor = AppSource.File("EditorView.xaml");
        string roll = AppSource.File("PianoRollView.xaml");

        Assert.Contains("AutomationProperties.Name=\"{Binding TempoText, StringFormat='Tempo, {0}'}\"", roll);
        Assert.Contains("AutomationProperties.Name=\"{Binding Status.Track, StringFormat='Track, {0}'}\"", editor);
        // These buttons' own words name them already ("Tracks: 2 of 3", "Bar 3 of 10", "Off scale (4)", "Stop").
        foreach (string fixedName in new[] { "Tracks", "Bar", "Typing goes to", "Entry mode", "Active voice" })
        {
            Assert.DoesNotMatch($"<(Button|ToggleButton)\\b[^>]*Content=\"\\{{Binding[^>]*AutomationProperties\\.Name=\"{fixedName}\"", editor);
        }

        Assert.DoesNotContain("AutomationProperties.Name=\"Off scale notes\" />", roll);
        Assert.DoesNotContain("AutomationProperties.Name=\"Record\"", roll);
    }

    [Fact]
    public void TheTuningOfTheSidePanel_IsReadWithItsName()
    {
        Assert.Contains("<MultiBinding StringFormat=\"{}{0}: {1}\">", AppSource.File("EditorView.xaml"));
    }

    private static string AppFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "src", "GuitarProWizard.App");
    }
}
